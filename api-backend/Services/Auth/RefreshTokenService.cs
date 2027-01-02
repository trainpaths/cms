using api_backend.Models.Auth;
using api_backend.Models.Auth.JWT;
using api_backend.Services.Auth.JWT;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Auth;

public record IssuedRefreshToken(string RawToken, DateTimeOffset ExpiresAt);

public record RefreshTokenRotation(Guid UserId, Guid ReplacementId, DateTimeOffset? TwoFactorAt);

/// <summary>Refresh-token issue, rotation (with reuse detection) and revocation for all principals.</summary>
public class RefreshTokenService(AppDbContext db, JwtTokenService tokens, ILogger<RefreshTokenService> logger)
{
	// Re-presenting a token this soon after rotation is a race (e.g. two tabs), not theft.
	private static readonly TimeSpan ReuseGracePeriod = TimeSpan.FromSeconds(30);

	/// <summary>Stages a token; the caller saves.</summary>
	public IssuedRefreshToken Add(UserType type, Guid userId, string? ip, Guid? id = null, DateTimeOffset? twoFactorAt = null)
	{
		var generated = tokens.CreateRefreshToken();
		db.RefreshTokens.Add(new RefreshToken
		{
			Id = id ?? Guid.NewGuid(),
			TokenHash = generated.TokenHash,
			UserType = type,
			CustomerId = type == UserType.Customer ? userId : null,
			StaffId = type == UserType.Staff ? userId : null,
			ExpiresAt = generated.ExpiresAt,
			CreatedByIp = ip,
			TwoFactorAt = twoFactorAt,
		});
		return new IssuedRefreshToken(generated.RawToken, generated.ExpiresAt);
	}

	/// <summary>
	/// Revokes the token and reserves its successor's id; null if invalid or a concurrent rotation won.
	/// Reuse of an already rotated token revokes all of the user's sessions. Needs a transaction that also saves the
	/// successor: it locks the user's row (see <see cref="SaveAndRevokeAllAsync"/>).
	/// </summary>
	public async Task<RefreshTokenRotation?> RotateAsync(string rawToken, UserType type, CancellationToken ct = default)
	{
		var hash = tokens.HashRefreshToken(rawToken);
		var existing = await db.RefreshTokens
			.AsNoTracking()
			.FirstOrDefaultAsync(t => t.TokenHash == hash && t.UserType == type, ct);
		if (existing is null) return null;

		var userId = (existing.CustomerId ?? existing.StaffId)!.Value;
		var now = DateTimeOffset.UtcNow;

		if (existing.RevokedAt is { } revokedAt)
		{
			if (existing.ReplacedByTokenId is not null && now - revokedAt > ReuseGracePeriod)
			{
				logger.LogWarning(
					"Refresh token reuse detected for {UserType} {UserId}; revoking all sessions.", type, userId);
				await RevokeAllAsync(type, userId, ct);
			}
			return null;
		}

		if (existing.ExpiresAt <= now) return null;

		await LockUserAsync(type, userId, ct);
		// Atomic claim: only one concurrent rotation updates the row.
		var replacementId = Guid.NewGuid();
		var claimed = await db.RefreshTokens
			.Where(t => t.Id == existing.Id && t.RevokedAt == null)
			.ExecuteUpdateAsync(s => s
				.SetProperty(t => t.RevokedAt, now)
				.SetProperty(t => t.ReplacedByTokenId, (Guid?)replacementId), ct);

		if (claimed == 0) return null;

		// read under the lock: a 2FA code may have been entered since `existing` was loaded
		var twoFactorAt = await db.RefreshTokens.Where(t => t.Id == existing.Id).Select(t => t.TwoFactorAt).SingleAsync(ct);
		return new RefreshTokenRotation(userId, replacementId, twoFactorAt);
	}

	public async Task<bool> RevokeAsync(string rawToken, UserType type, CancellationToken ct = default)
	{
		var hash = tokens.HashRefreshToken(rawToken);
		var token = await db.RefreshTokens
			.FirstOrDefaultAsync(t => t.TokenHash == hash && t.UserType == type, ct);
		if (token is null || !token.IsActive) return false;

		token.RevokedAt = DateTimeOffset.UtcNow;
		await db.SaveChangesAsync(ct);
		return true;
	}

	/// <summary>
	/// Saves the tracked change of the user (new password) and ends every session, in one transaction. The save locks the
	/// user's row: a refresh under way has either stored its new token by then (revoked here) or finds its old one revoked.
	/// </summary>
	public async Task SaveAndRevokeAllAsync(UserType type, Guid userId, CancellationToken ct = default)
	{
		await using var tx = await db.Database.BeginTransactionAsync(ct);
		await db.SaveChangesAsync(ct);
		await RevokeAllAsync(type, userId, ct);
		await tx.CommitAsync(ct);
	}

	/// <summary>Same lock as an UPDATE of the row; released with the transaction.</summary>
	public Task LockUserAsync(UserType type, Guid userId, CancellationToken ct) => type == UserType.Customer
		? db.Database.ExecuteSqlAsync($"""SELECT 1 FROM customers WHERE "Id" = {userId} FOR NO KEY UPDATE""", ct)
		: db.Database.ExecuteSqlAsync($"""SELECT 1 FROM staff WHERE "Id" = {userId} FOR NO KEY UPDATE""", ct);

	/// <summary>The session behind the cookie still runs: the access token alone outlives a reset by up to 15 minutes.</summary>
	public Task<bool> IsActiveAsync(string? rawToken, UserType type, Guid userId, CancellationToken ct = default) =>
		string.IsNullOrEmpty(rawToken) ? Task.FromResult(false) : Active(rawToken, type, userId).AnyAsync(ct);

	/// <summary>The session got a 2FA code just now; false if it has ended.</summary>
	public async Task<bool> SetTwoFactorAtAsync(string? rawToken, Guid staffId, DateTimeOffset at, CancellationToken ct = default) =>
		!string.IsNullOrEmpty(rawToken) && await Active(rawToken, UserType.Staff, staffId)
			.ExecuteUpdateAsync(s => s.SetProperty(t => t.TwoFactorAt, at), ct) > 0;

	private IQueryable<RefreshToken> Active(string rawToken, UserType type, Guid userId)
	{
		var hash = tokens.HashRefreshToken(rawToken);
		var now = DateTimeOffset.UtcNow;
		return db.RefreshTokens.Where(t => t.TokenHash == hash && t.UserType == type && t.RevokedAt == null && t.ExpiresAt > now
			&& (t.CustomerId == userId || t.StaffId == userId));
	}

	/// <summary>Logins that wait for their 2FA code start over.</summary>
	public Task<int> EndPendingLoginsAsync(Guid staffId, CancellationToken ct = default) => db.VerificationTokens
		.Where(t => t.StaffId == staffId && t.Purpose == VerificationTokenPurpose.StaffLogin && t.ConsumedAt == null)
		.ExecuteUpdateAsync(s => s.SetProperty(t => t.ConsumedAt, DateTimeOffset.UtcNow), ct);

	public async Task<int> RevokeAllAsync(UserType type, Guid userId, CancellationToken ct = default)
	{
		var now = DateTimeOffset.UtcNow;
		if (type == UserType.Staff)
		{
			// staff row first, like every other path: the other order can deadlock with a login under way
			await db.Staff.Where(s => s.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(x => x.SessionsEndedAt, now), ct);
			await EndPendingLoginsAsync(userId, ct);
		}
		var active = db.RefreshTokens.Where(t => t.RevokedAt == null && t.ExpiresAt > now);
		active = type == UserType.Customer
			? active.Where(t => t.CustomerId == userId)
			: active.Where(t => t.StaffId == userId);
		return await active.ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
	}
}
