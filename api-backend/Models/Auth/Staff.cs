using api_backend.Models.Auth.JWT;

namespace api_backend.Models.Auth;

/// <summary>
/// An internal user (admin / staff). Lives in its own table, separate from
/// <see cref="Customer"/>. Has DB-backed, runtime-assignable roles via
/// <see cref="StaffRole"/> so a template consumer can define whatever roles
/// the concrete website needs (e.g. "RestaurantOwner", "KitchenStaff", "SuperAdmin").
/// </summary>
public class Staff : IAuthPrincipal
{
	public Guid Id { get; set; } = Guid.NewGuid();

	public required string Email { get; set; }
	public required string PasswordHash { get; set; }

	public string? DisplayName { get; set; }

	/// <summary>
	/// Optional free-form tenant/organisation key. Lets the same staff table back a
	/// multi-tenant template ("this staff user belongs to restaurant X") without
	/// forcing a tenant model on consumers who don't need one.
	/// </summary>
	public string? OrganizationId { get; set; }

	public bool IsActive { get; set; } = true;

	/// <summary>
	/// The password was set by a super admin (new account, reset): until the owner changes it, their tokens carry
	/// <see cref="AuthClaims.PasswordChangeRequired"/> and only reach the session endpoints.
	/// </summary>
	public bool MustChangePassword { get; set; }

	/// <summary>Secret of the authenticator app, encrypted (<see cref="Services.Auth.TwoFactor.TwoFactorCrypto"/>).</summary>
	public string? TotpSecret { get; set; }

	/// <summary>A new secret until its first code was confirmed (set-up, new phone).</summary>
	public string? TotpPendingSecret { get; set; }

	/// <summary>Since when 2FA is on; null = still to set up, which every staff policy but StaffSession waits for.</summary>
	public DateTimeOffset? TotpConfirmedAt { get; set; }

	/// <summary>Time step of the last code used: each works once.</summary>
	public long? TotpLastStep { get; set; }

	/// <summary>Wrong codes in a row. Only someone with the password gets that far.</summary>
	public int FailedCodes { get; set; }
	public DateTimeOffset? CodesLockedUntil { get; set; }

	/// <summary>
	/// Wrong passwords in a row. Anybody can cause these, so the lock doesn't apply to networks the account logged in from
	/// before: a stranger can't keep the owner out.
	/// </summary>
	public int FailedPasswords { get; set; }
	public DateTimeOffset? PasswordLockedUntil { get; set; }

	/// <summary>When all sessions were ended last: access tokens from before are refused (<see cref="Services.Auth.ActiveStaffHandler"/>).</summary>
	public DateTimeOffset? SessionsEndedAt { get; set; }

	public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
	public DateTimeOffset? UpdatedAt { get; set; }
	public DateTimeOffset? LastLoginAt { get; set; }

	public ICollection<StaffRole> StaffRoles { get; set; } = new List<StaffRole>();
	public ICollection<StaffRecoveryCode> RecoveryCodes { get; set; } = new List<StaffRecoveryCode>();
	public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();

	/// <summary>Back to "2FA still to set up", locks included. The recovery codes are rows of their own.</summary>
	public void ClearTwoFactor()
	{
		TotpSecret = TotpPendingSecret = null;
		TotpConfirmedAt = null;
		TotpLastStep = null;
		FailedCodes = FailedPasswords = 0;
		CodesLockedUntil = PasswordLockedUntil = null;
	}
}