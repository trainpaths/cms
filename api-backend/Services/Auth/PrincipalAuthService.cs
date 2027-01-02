using api_backend.Models.Auth;
using api_backend.Models.Auth.JWT;
using api_backend.Models.Dto;
using api_backend.Services.Auth.JWT;
using api_backend.Services.Auth.TwoFactor;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Auth;

/// <summary>Response body plus the refresh token, which the controller puts in a cookie.</summary>
public record AuthResult(AuthResponse Response, IssuedRefreshToken Refresh)
{
	public string AccessToken => Response.AccessToken;
	public UserInfo User => Response.User;
}

/// <summary>Auth flows shared by <see cref="CustomerAuthService"/> and <see cref="StaffAuthService"/>.</summary>
public abstract class PrincipalAuthService<TUser>(
	AppDbContext db,
	PasswordHashService hasher,
	JwtTokenService tokens,
	RefreshTokenService refreshTokens)
	where TUser : class, IAuthPrincipal
{
	protected AppDbContext Db { get; } = db;
	protected PasswordHashService Hasher { get; } = hasher;
	protected JwtTokenService Tokens { get; } = tokens;
	protected RefreshTokenService RefreshTokens { get; } = refreshTokens;

	protected abstract UserType Type { get; }

	protected virtual IQueryable<TUser> Users => Db.Set<TUser>();

	protected abstract UserInfo ToUserInfo(TUser user);
	protected abstract AccessToken CreateAccessToken(TUser user, DateTimeOffset? twoFactorAt);

	/// <summary>The owner chose a new password (saved with the change).</summary>
	protected virtual void OnPasswordChanged(TUser user) { }

	/// <summary>An outdated hash is replaced (saved with the login).</summary>
	protected bool VerifyPassword(TUser user, string password)
	{
		if (!Hasher.Verify(user.PasswordHash, password, out var needsRehash)) return false;
		if (needsRehash) user.PasswordHash = Hasher.Hash(password);
		return true;
	}

	public async Task<AuthResult?> RefreshAsync(string? rawRefreshToken, string? ip, CancellationToken ct = default)
	{
		if (string.IsNullOrEmpty(rawRefreshToken)) return null;

		// one transaction: RotateAsync locks the user's row, so a password change waits and then ends the new session too
		await using var tx = await Db.Database.BeginTransactionAsync(ct);
		var result = await RotateAndIssueAsync(rawRefreshToken, ip, ct);
		// also without a result: a detected reuse has revoked the sessions
		await tx.CommitAsync(ct);
		return result;
	}

	private async Task<AuthResult?> RotateAndIssueAsync(string rawRefreshToken, string? ip, CancellationToken ct)
	{
		var rotation = await RefreshTokens.RotateAsync(rawRefreshToken, Type, ct);
		if (rotation is null) return null;

		var user = await Users.FirstOrDefaultAsync(u => u.Id == rotation.UserId, ct);
		if (user is null || !user.IsActive) return null;

		return await IssueAsync(user, ip, ct, rotation.ReplacementId, rotation.TwoFactorAt);
	}

	public Task<bool> LogoutAsync(string? rawRefreshToken, CancellationToken ct = default) =>
		string.IsNullOrEmpty(rawRefreshToken)
			? Task.FromResult(false)
			: RefreshTokens.RevokeAsync(rawRefreshToken, Type, ct);

	public async Task<bool> ChangePasswordAsync(
		Guid userId, string currentPassword, string newPassword, CancellationToken ct = default)
	{
		var user = await Db.Set<TUser>().FirstOrDefaultAsync(u => u.Id == userId, ct);
		if (user is null || !user.IsActive) return false;
		var checkedHash = user.PasswordHash;
		if (!Hasher.Verify(checkedHash, currentPassword)) return false;
		var newHash = Hasher.Hash(newPassword);

		// hashing takes a while: a password reset meanwhile must win over the holder of the old one
		await using var tx = await Db.Database.BeginTransactionAsync(ct);
		await RefreshTokens.LockUserAsync(Type, userId, ct);
		await Db.Entry(user).ReloadAsync(ct); // detached = deleted
		if (Db.Entry(user).State == EntityState.Detached || !user.IsActive || user.PasswordHash != checkedHash) return false;

		user.PasswordHash = newHash;
		user.UpdatedAt = DateTimeOffset.UtcNow;
		OnPasswordChanged(user);

		await Db.SaveChangesAsync(ct);
		await RefreshTokens.RevokeAllAsync(Type, userId, ct);
		await tx.CommitAsync(ct);
		return true;
	}

	public async Task<UserInfo?> UpdateProfileAsync(Guid userId, string? displayName, CancellationToken ct = default)
	{
		var user = await Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
		if (user is null || !user.IsActive) return null;

		user.DisplayName = displayName;
		user.UpdatedAt = DateTimeOffset.UtcNow;
		await Db.SaveChangesAsync(ct);
		return ToUserInfo(user);
	}

	public async Task<UserInfo?> GetMeAsync(Guid userId, CancellationToken ct = default)
	{
		var user = await Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, ct);
		return user is null ? null : ToUserInfo(user);
	}

	// Single SaveChanges for everything pending (new user, LastLoginAt, refresh token).
	protected async Task<AuthResult> IssueAsync(
		TUser user, string? ip, CancellationToken ct, Guid? refreshTokenId = null, DateTimeOffset? twoFactorAt = null)
	{
		var refresh = RefreshTokens.Add(Type, user.Id, ip, refreshTokenId, twoFactorAt);
		await Db.SaveChangesAsync(ct);

		return new AuthResult(ToResponse(user, twoFactorAt), refresh);
	}

	protected AuthResponse ToResponse(TUser user, DateTimeOffset? twoFactorAt)
	{
		var access = CreateAccessToken(user, twoFactorAt);
		return new AuthResponse(access.Token, access.ExpiresAt, ToUserInfo(user), twoFactorAt + FreshCode.Lifetime);
	}

	protected static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
