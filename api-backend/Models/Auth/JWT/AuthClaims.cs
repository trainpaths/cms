namespace api_backend.Models.Auth.JWT;

/// <summary>Custom claim types and authorization policy names used across the template.</summary>
public static class AuthClaims
{
	/// <summary>"customer" or "staff" — lets one middleware serve both principal kinds.</summary>
	public const string UserType = "user_type";

	/// <summary>Optional tenant/organisation scope carried for staff users.</summary>
	public const string OrganizationId = "org_id";

	/// <summary>Present while a staff user still has a temporary password; every staff policy but StaffSession refuses it.</summary>
	public const string PasswordChangeRequired = "pwd_change";

	/// <summary>Present while a staff user has no 2FA yet; every staff policy but StaffSession refuses it.</summary>
	public const string TwoFactorSetupRequired = "2fa_setup";

	/// <summary>When the session last got a 2FA code (Unix seconds).</summary>
	public const string TwoFactorAt = "2fa_at";

	public const string CustomerUserType = "customer";
	public const string StaffUserType = "staff";
}

public static class AuthPolicies
{
	public const string CustomerOnly = "CustomerOnly";

	/// <summary>Staff, with the account checked in the database (not blocked, deleted or reset, 2FA on, since the token was issued).</summary>
	public const string StaffOnly = "StaffOnly";

	/// <summary>Any staff session, also one that must change its temporary password or set up 2FA first.</summary>
	public const string StaffSession = "StaffSession";

	/// <summary>Super admins; account and role checked in the database like <see cref="StaffOnly"/>.</summary>
	public const string SuperAdmin = "SuperAdmin";
}

/// <summary>Rate-limiter policies, partitioned per client IP.</summary>
public static class RateLimitPolicies
{
	/// <summary>Credential and email endpoints.</summary>
	public const string Credentials = "auth-credentials";

	/// <summary>Session endpoints (refresh, logout, me, profile).</summary>
	public const string General = "auth";

	/// <summary>Page editor + public page reads; higher budget because the editor autosaves.</summary>
	public const string Pages = "pages";

	/// <summary>Newsletter signups: a few per visitor, each may send an email.</summary>
	public const string Newsletter = "newsletter";
}
