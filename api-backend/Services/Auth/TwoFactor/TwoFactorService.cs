using System.Security.Cryptography;
using api_backend.Models.Auth;
using api_backend.Models.Auth.JWT;
using api_backend.Models.Dto;
using api_backend.Services.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_backend.Services.Auth.TwoFactor;

/// <summary>
/// The second factor of staff accounts: set-up, codes, recovery codes, reset. Sessions are
/// <see cref="StaffAuthService"/>'s. Design: claude-context/ARCHITECTURE.md → Two-factor login.
/// </summary>
public class TwoFactorService(
	AppDbContext db,
	TwoFactorCrypto crypto,
	RefreshTokenService refreshTokens,
	IOptions<EmailOptions> site,
	ILogger<TwoFactorService> logger)
{
	public const int RecoveryCodeCount = 10;

	// 32 characters without l, o, 0, 1: 5 random bits each, no modulo bias
	private const string RecoveryAlphabet = "abcdefghijkmnpqrstuvwxyz23456789";

	/// <summary>False also when the secret was encrypted with another key: the account sets 2FA up again.</summary>
	public bool IsSetUp(Staff staff) =>
		staff.TotpConfirmedAt is not null && crypto.Unprotect(staff.Id, staff.TotpSecret) is not null;

	public async Task<TwoFactorStatus?> StatusAsync(Guid staffId, CancellationToken ct) =>
		await db.Staff.Where(s => s.Id == staffId && s.TotpConfirmedAt != null)
			.Select(s => new TwoFactorStatus(s.TotpConfirmedAt!.Value, s.RecoveryCodes.Count(c => c.UsedAt == null)))
			.FirstOrDefaultAsync(ct);

	/// <summary>A new secret, in use only once a code of it was confirmed: until then the old app keeps working.</summary>
	public async Task<TwoFactorSetup> BeginSetupAsync(Staff staff, CancellationToken ct)
	{
		var secret = RandomNumberGenerator.GetBytes(Totp.SecretBytes);
		staff.TotpPendingSecret = crypto.Protect(staff.Id, secret);
		await db.SaveChangesAsync(ct);
		// the name in the app's list
		var issuer = Uri.TryCreate(site.Value.LinkBaseUrl, UriKind.Absolute, out var url) ? url.Host : "CMS";
		return new TwoFactorSetup(Totp.ToBase32(secret), Totp.Uri(issuer, staff.Email, secret));
	}

	/// <summary>Takes the pending secret into use; the recovery codes, or null for a wrong code. The caller saves.</summary>
	public async Task<string[]?> EnableAsync(Staff staff, string code, CancellationToken ct)
	{
		var now = DateTimeOffset.UtcNow;
		if (crypto.Unprotect(staff.Id, staff.TotpPendingSecret) is not { } secret
			|| Totp.Match(secret, Normalize(code), now, null) is not { } step)
			return null;

		staff.TotpSecret = staff.TotpPendingSecret;
		staff.TotpPendingSecret = null;
		staff.TotpConfirmedAt = now;
		staff.TotpLastStep = step;
		staff.FailedCodes = 0;
		staff.CodesLockedUntil = null;
		logger.LogInformation("Staff {StaffId} set up two-factor login.", staff.Id);
		return await ReplaceRecoveryCodesAsync(staff.Id, ct);
	}

	/// <summary>New recovery codes, the old ones stop working. Readable only now. The caller saves.</summary>
	public async Task<string[]> ReplaceRecoveryCodesAsync(Guid staffId, CancellationToken ct)
	{
		await db.StaffRecoveryCodes.Where(c => c.StaffId == staffId).ExecuteDeleteAsync(ct);
		var codes = new string[RecoveryCodeCount];
		for (var i = 0; i < codes.Length; i++)
		{
			var code = RandomNumberGenerator.GetString(RecoveryAlphabet, 10);
			db.StaffRecoveryCodes.Add(new StaffRecoveryCode { StaffId = staffId, CodeHash = crypto.HashRecoveryCode(staffId, code) });
			codes[i] = $"{code[..5]}-{code[5..]}";
		}
		return codes;
	}

	/// <summary>
	/// Checks and uses up a code of the app or a recovery code; null = right, else what to tell the user. The caller holds
	/// the account's row lock (<see cref="RefreshTokenService.LockUserAsync"/>, <paramref name="staff"/> read after it), so
	/// parallel requests can neither use a code twice nor guess past the limit, and saves in both cases.
	/// </summary>
	public async Task<string?> UseCodeAsync(Staff staff, string code, CancellationToken ct)
	{
		var now = DateTimeOffset.UtcNow;
		if (staff.CodesLockedUntil > now) return Locked(staff.CodesLockedUntil.Value, now);

		code = Normalize(code);
		// two logins within 30 s: the app still shows the same code. No wrong guess, so it doesn't count as one
		if (IsUsed(staff, code, now)) return "This code was already used. Wait for the next one.";

		if (await MatchesAsync(staff, code, now, ct))
		{
			staff.FailedCodes = 0;
			staff.CodesLockedUntil = null;
			return null;
		}

		staff.FailedCodes++;
		staff.CodesLockedUntil = LoginLockout.Until(staff.FailedCodes, now);
		if (staff.CodesLockedUntil is not { } until) return "Wrong code.";

		logger.LogWarning("Staff {StaffId}: {Count} wrong codes in a row, locked until {Until}.", staff.Id, staff.FailedCodes, until);
		await refreshTokens.EndPendingLoginsAsync(staff.Id, ct);
		return Locked(until, now);
	}

	public static string Locked(DateTimeOffset until, DateTimeOffset now) =>
		$"Too many wrong codes. Try again in {Math.Ceiling((until - now).TotalMinutes)} min.";

	private bool IsUsed(Staff staff, string code, DateTimeOffset now) =>
		crypto.Unprotect(staff.Id, staff.TotpSecret) is { } secret
		&& Totp.Match(secret, code, now, null) is not null && Totp.Match(secret, code, now, staff.TotpLastStep) is null;

	private async Task<bool> MatchesAsync(Staff staff, string code, DateTimeOffset now, CancellationToken ct)
	{
		if (code.Length == 6)
		{
			if (crypto.Unprotect(staff.Id, staff.TotpSecret) is not { } secret
				|| Totp.Match(secret, code, now, staff.TotpLastStep) is not { } step)
				return false;
			staff.TotpLastStep = step;
			return true;
		}

		var hash = crypto.HashRecoveryCode(staff.Id, code);
		var used = await db.StaffRecoveryCodes
			.Where(c => c.StaffId == staff.Id && c.CodeHash == hash && c.UsedAt == null)
			.ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAt, now), ct);
		if (used == 0) return false;
		logger.LogWarning("Staff {StaffId} used a recovery code.", staff.Id);
		return true;
	}

	/// <summary>Takes the second factor away and ends the sessions: the next login sets it up again.</summary>
	public async Task ResetAsync(Staff staff, CancellationToken ct)
	{
		await using var tx = await db.Database.BeginTransactionAsync(ct);
		// again under the lock: a set-up confirmed since it was read must not survive
		await refreshTokens.LockUserAsync(UserType.Staff, staff.Id, ct);
		await db.Entry(staff).ReloadAsync(ct);
		staff.ClearTwoFactor();
		staff.UpdatedAt = DateTimeOffset.UtcNow;
		await db.SaveChangesAsync(ct);
		await db.StaffRecoveryCodes.Where(c => c.StaffId == staff.Id).ExecuteDeleteAsync(ct);
		await refreshTokens.RevokeAllAsync(UserType.Staff, staff.Id, ct);
		await tx.CommitAsync(ct);
		logger.LogWarning("Two-factor login of staff {StaffId} was reset.", staff.Id);
	}

	// "123 456", "ABCDE-FGHIJ"
	private static string Normalize(string code) =>
		new string(code.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
}
