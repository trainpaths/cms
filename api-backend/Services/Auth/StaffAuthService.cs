using System.Net;
using api_backend.Models.Auth;
using api_backend.Models.Auth.JWT;
using api_backend.Models.Dto;
using api_backend.Services.Auth.JWT;
using api_backend.Services.Auth.TwoFactor;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Auth;

/// <summary>The password was right: a session, or the <paramref name="Challenge"/> for the 2FA code.</summary>
public record StaffLogin(AuthResult? Session, string? Challenge);

public class StaffAuthService(
	AppDbContext db,
	PasswordHashService hasher,
	JwtTokenService tokens,
	RefreshTokenService refreshTokens,
	TwoFactorService twoFactor,
	ILogger<StaffAuthService> logger)
	: PrincipalAuthService<Staff>(db, hasher, tokens, refreshTokens)
{
	public const string DefaultRole = "staff";

	protected override UserType Type => UserType.Staff;

	protected override IQueryable<Staff> Users =>
		Db.Staff.Include(s => s.StaffRoles).ThenInclude(sr => sr.Role);

	protected override UserInfo ToUserInfo(Staff staff) =>
		new(staff.Id, staff.Email, staff.DisplayName, AuthClaims.StaffUserType, RoleNames(staff), staff.OrganizationId,
			staff.MustChangePassword, !twoFactor.IsSetUp(staff));

	protected override AccessToken CreateAccessToken(Staff staff, DateTimeOffset? twoFactorAt) =>
		Tokens.CreateAccessToken(staff.Id, staff.Email, AuthClaims.StaffUserType, RoleNames(staff), staff.OrganizationId,
			staff.MustChangePassword, !twoFactor.IsSetUp(staff), twoFactorAt);

	protected override void OnPasswordChanged(Staff staff) => staff.MustChangePassword = false;

	private static string[] RoleNames(Staff staff) => staff.StaffRoles.Select(sr => sr.Role.Name).ToArray();

	private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);

	/// <summary>Step 1, the password. Null for everything that fails, a locked account included.</summary>
	public async Task<StaffLogin?> LoginAsync(LoginRequest req, string? ip, CancellationToken ct = default)
	{
		var email = NormalizeEmail(req.Email);
		var now = DateTimeOffset.UtcNow;
		var found = await Db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.Email == email, ct);
		if (found is null || !found.IsActive
			|| found.PasswordLockedUntil > now && !await IsKnownNetworkAsync(found.Id, ip, ct))
		{
			Hasher.VerifyDummy(req.Password);
			return null;
		}
		var checkedHash = found.PasswordHash;
		if (!VerifyPassword(found, req.Password))
		{
			await CountWrongPasswordAsync(found.Id, ct);
			return null;
		}

		// hashing takes a while: a password change or the 2FA set-up meanwhile has ended all sessions, this one must not
		// slip through after it
		await using var tx = await Db.Database.BeginTransactionAsync(ct);
		var staff = await LockAsync(found.Id, ct);
		if (staff is null || staff.PasswordHash != checkedHash) return null;
		staff.PasswordHash = found.PasswordHash; // a new hash if the old one was outdated
		staff.FailedPasswords = 0;
		staff.PasswordLockedUntil = null;

		if (!twoFactor.IsSetUp(staff))
		{
			staff.LastLoginAt = now;
			var session = await IssueAsync(staff, ip, ct);
			await tx.CommitAsync(ct);
			return new StaffLogin(session, null);
		}

		var challenge = SecureToken.Create();
		Db.VerificationTokens.Add(new VerificationToken
		{
			TokenHash = challenge.TokenHash,
			Purpose = VerificationTokenPurpose.StaffLogin,
			StaffId = staff.Id,
			ExpiresAt = now + ChallengeLifetime,
		});
		await Db.SaveChangesAsync(ct);
		await tx.CommitAsync(ct);
		return new StaffLogin(null, challenge.RawToken);
	}

	/// <summary>Step 2, the code. NotFound = the challenge is unknown, used or expired: start over.</summary>
	public async Task<ServiceResult<AuthResult>> VerifyLoginAsync(
		VerifyLoginRequest req, string? ip, CancellationToken ct = default)
	{
		var hash = SecureToken.Hash(req.Challenge);
		var now = DateTimeOffset.UtcNow;
		var challenge = Db.VerificationTokens.Where(t => t.TokenHash == hash
			&& t.Purpose == VerificationTokenPurpose.StaffLogin && t.ConsumedAt == null && t.ExpiresAt > now);
		if (await challenge.Select(t => t.StaffId).FirstOrDefaultAsync(ct) is not { } staffId) return ServiceResult.NotFound;

		await using var tx = await Db.Database.BeginTransactionAsync(ct);
		var staff = await LockAsync(staffId, ct);
		// again under the lock: a password or 2FA reset meanwhile has ended it
		if (staff is null || !await challenge.AnyAsync(ct)) return ServiceResult.NotFound;

		if (await twoFactor.UseCodeAsync(staff, req.Code, ct) is { } wrong)
		{
			await Db.SaveChangesAsync(ct);
			await tx.CommitAsync(ct);
			return ServiceResult.Invalid(wrong);
		}

		await challenge.ExecuteUpdateAsync(s => s.SetProperty(t => t.ConsumedAt, now), ct);
		staff.LastLoginAt = now;
		var result = await IssueAsync(staff, ip, ct, twoFactorAt: now);
		await tx.CommitAsync(ct);
		return ServiceResult.Ok(result);
	}

	/// <summary>A code within the session, for critical actions. NotFound = the session has ended.</summary>
	public async Task<ServiceResult<AuthResponse>> VerifySessionAsync(
		Guid staffId, string? session, string code, CancellationToken ct = default)
	{
		await using var tx = await Db.Database.BeginTransactionAsync(ct);
		var staff = await LockAsync(staffId, ct);
		if (staff is null || !await RefreshTokens.IsActiveAsync(session, Type, staffId, ct)) return ServiceResult.NotFound;

		var wrong = await twoFactor.UseCodeAsync(staff, code, ct);
		var now = DateTimeOffset.UtcNow;
		if (wrong is null) await RefreshTokens.SetTwoFactorAtAsync(session, staffId, now, ct);
		await Db.SaveChangesAsync(ct);
		await tx.CommitAsync(ct);
		return wrong is null ? ServiceResult.Ok(ToResponse(staff, now)) : ServiceResult.Invalid(wrong);
	}

	/// <summary>
	/// Whether <see cref="BeginSetupAsync"/> / <see cref="ConfirmSetupAsync"/> replace a working second factor: needs a fresh
	/// code, or an open session could swap it.
	/// </summary>
	public async Task<bool> HasTwoFactorAsync(Guid staffId, CancellationToken ct = default) =>
		await Db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.Id == staffId, ct) is { } staff && twoFactor.IsSetUp(staff);

	/// <summary>NotFound = the session has ended.</summary>
	public async Task<ServiceResult<TwoFactorSetup>> BeginSetupAsync(Guid staffId, string? session, CancellationToken ct = default)
	{
		await using var tx = await Db.Database.BeginTransactionAsync(ct);
		var staff = await LockAsync(staffId, ct);
		if (staff is null || !await RefreshTokens.IsActiveAsync(session, Type, staffId, ct)) return ServiceResult.NotFound;
		if (staff.MustChangePassword) return ServiceResult.Invalid("Change the temporary password first.");
		var setup = await twoFactor.BeginSetupAsync(staff, ct);
		await tx.CommitAsync(ct);
		return ServiceResult.Ok(setup);
	}

	/// <summary>Turns 2FA on with the first code of the app; every other session ends, this one continues as a new one.</summary>
	public async Task<ServiceResult<(AuthResult Session, string[] RecoveryCodes)>> ConfirmSetupAsync(
		Guid staffId, string? session, string code, string? ip, CancellationToken ct = default)
	{
		await using var tx = await Db.Database.BeginTransactionAsync(ct);
		var staff = await LockAsync(staffId, ct);
		if (staff is null || !await RefreshTokens.IsActiveAsync(session, Type, staffId, ct)) return ServiceResult.NotFound;
		if (staff.MustChangePassword) return ServiceResult.Invalid("Change the temporary password first.");
		if (await twoFactor.EnableAsync(staff, code, ct) is not { } recoveryCodes)
			return ServiceResult.Invalid("Wrong code. Check that the time on your phone is right.");

		await RefreshTokens.RevokeAllAsync(Type, staffId, ct);
		var result = await IssueAsync(staff, ip, ct, twoFactorAt: DateTimeOffset.UtcNow);
		await tx.CommitAsync(ct);
		return ServiceResult.Ok((result, recoveryCodes));
	}

	public async Task<string[]> NewRecoveryCodesAsync(Guid staffId, CancellationToken ct = default)
	{
		await using var tx = await Db.Database.BeginTransactionAsync(ct);
		await RefreshTokens.LockUserAsync(Type, staffId, ct);
		var codes = await twoFactor.ReplaceRecoveryCodesAsync(staffId, ct);
		await Db.SaveChangesAsync(ct);
		await tx.CommitAsync(ct);
		return codes;
	}

	/// <summary>The account as it is under its row lock; null if deleted or blocked.</summary>
	private async Task<Staff?> LockAsync(Guid staffId, CancellationToken ct)
	{
		await RefreshTokens.LockUserAsync(Type, staffId, ct);
		return await Users.FirstOrDefaultAsync(s => s.Id == staffId && s.IsActive, ct);
	}

	private async Task CountWrongPasswordAsync(Guid staffId, CancellationToken ct)
	{
		await using var tx = await Db.Database.BeginTransactionAsync(ct);
		if (await LockAsync(staffId, ct) is not { } staff) return;
		staff.FailedPasswords++;
		staff.PasswordLockedUntil = LoginLockout.Until(staff.FailedPasswords, DateTimeOffset.UtcNow);
		await Db.SaveChangesAsync(ct);
		await tx.CommitAsync(ct);
		if (staff.PasswordLockedUntil is { } until)
			logger.LogWarning("Staff {StaffId}: {Count} wrong passwords in a row, locked until {Until}.",
				staff.Id, staff.FailedPasswords, until);
	}

	/// <summary>The account logged in from this address (IPv6: network) before, as far as its sessions tell.</summary>
	private async Task<bool> IsKnownNetworkAsync(Guid staffId, string? ip, CancellationToken ct)
	{
		if (!IPAddress.TryParse(ip, out var address)) return false;
		var network = ClientPartition.Of(address);
		var known = await Db.RefreshTokens.Where(t => t.StaffId == staffId && t.CreatedByIp != null)
			.Select(t => t.CreatedByIp!).Distinct().ToListAsync(ct);
		return known.Any(k => IPAddress.TryParse(k, out var a) && ClientPartition.Of(a) == network);
	}

	// Called by an admin: the new account is not signed in and must replace the password at its first login.
	public async Task<ServiceResult<UserInfo>> RegisterAsync(StaffRegisterRequest req, CancellationToken ct = default)
	{
		var email = NormalizeEmail(req.Email);
		if (await Db.Staff.AnyAsync(s => s.Email == email, ct))
			return ServiceResult.Conflict();

		var requested = (req.Roles is { Length: > 0 } ? req.Roles : [DefaultRole])
			.Select(r => r.Trim().ToLowerInvariant())
			.Distinct()
			.ToArray();
		var roles = await Db.Roles.Where(r => requested.Contains(r.Name)).ToListAsync(ct);
		// silently dropped, a typo would create an account with other rights than asked for
		if (requested.Except(roles.Select(r => r.Name)).FirstOrDefault() is { } unknown)
			return ServiceResult.Invalid($"Unknown role \"{unknown}\".");

		var staff = new Staff
		{
			Email = email,
			PasswordHash = Hasher.Hash(req.Password),
			DisplayName = req.DisplayName,
			OrganizationId = req.OrganizationId,
			MustChangePassword = true,
		};

		foreach (var role in roles)
			staff.StaffRoles.Add(new StaffRole { Role = role, Staff = staff });

		Db.Staff.Add(staff);
		try
		{
			await Db.SaveChangesAsync(ct);
		}
		catch (DbUpdateException ex) when (ex.IsUniqueViolation())
		{
			return ServiceResult.Conflict();
		}

		return ServiceResult.Ok(ToUserInfo(staff));
	}
}
