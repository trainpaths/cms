using System.ComponentModel.DataAnnotations;

namespace api_backend.Models.Dto;

/// <summary>
/// The password was right. Either the session (an account without 2FA yet: it opens nothing but the set-up), or a
/// <paramref name="Challenge"/> to send with the code to <c>login/verify</c>.
/// </summary>
public record StaffLoginResponse(AuthResponse? Session, string? Challenge);

public record VerifyLoginRequest(
	[Required, MaxLength(512)] string Challenge,
	[Required, MaxLength(32)] string Code);

public record TwoFactorCodeRequest(
	[Required, MaxLength(32)] string Code);

/// <summary>For the authenticator app: <paramref name="Uri"/> as a QR code, <paramref name="Secret"/> to type in.</summary>
public record TwoFactorSetup(string Secret, string Uri);

/// <summary>2FA is on. The recovery codes are readable only here.</summary>
public record TwoFactorEnabled(AuthResponse Session, string[] RecoveryCodes);

public record RecoveryCodesResponse(string[] RecoveryCodes);

public record TwoFactorStatus(DateTimeOffset EnabledAt, int RecoveryCodesLeft);
