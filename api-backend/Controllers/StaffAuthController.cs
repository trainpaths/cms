using api_backend.Models.Auth.JWT;
using api_backend.Models.Dto;
using api_backend.Services;
using api_backend.Services.Auth;
using api_backend.Services.Auth.TwoFactor;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace api_backend.Controllers;

[ApiController]
[Route("api/auth/staff")]
[EnableRateLimiting(RateLimitPolicies.General)]
public class StaffAuthController(StaffAuthService auth) : AuthControllerBase
{
	protected override string CookiePath => "/api/auth/staff";

	private static readonly ProblemTitles RegisterTitles =
		new(NotFound: "Not found.", Invalid: "Invalid account.", Conflict: "Email already in use.");

	// No open staff signup; drop attribute to allow self-service.
	[Authorize(Policy = AuthPolicies.SuperAdmin)]
	[HttpPost("register")]
	[RequireFreshCode]
	public async Task<ActionResult<UserInfo>> Register(StaffRegisterRequest req, CancellationToken ct)
	{
		var result = await auth.RegisterAsync(req, ct);
		return result.Error is null ? Ok(result.Value) : this.ToProblem(result, RegisterTitles);
	}

	[HttpPost("login")]
	[EnableRateLimiting(RateLimitPolicies.Credentials)]
	public async Task<ActionResult<StaffLoginResponse>> Login(LoginRequest req, CancellationToken ct)
	{
		var result = await auth.LoginAsync(req, ClientIp, ct);
		if (result is null)
			// the same for everyone: a lock must not show that the account exists
			return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid credentials.",
				detail: "Invalid credentials. After several wrong tries, logging in pauses for a few minutes.");
		if (result.Session is { } session) SetSessionCookie(session);
		return Ok(new StaffLoginResponse(result.Session?.Response, result.Challenge));
	}

	/// <summary>Second step of the login: the code of the authenticator app, or a recovery code.</summary>
	[HttpPost("login/verify")]
	[EnableRateLimiting(RateLimitPolicies.Credentials)]
	public async Task<ActionResult<AuthResponse>> VerifyLogin(VerifyLoginRequest req, CancellationToken ct)
	{
		var result = await auth.VerifyLoginAsync(req, ClientIp, ct);
		return result.Error switch
		{
			null => StartSession(result.Value!),
			ServiceError.NotFound => Problem(statusCode: StatusCodes.Status401Unauthorized, title: "The login expired. Start again."),
			_ => this.ToProblem(result, CodeTitles),
		};
	}

	[Authorize(Policy = AuthPolicies.StaffOnly)]
	[HttpGet("2fa")]
	public async Task<ActionResult<TwoFactorStatus>> TwoFactorStatus([FromServices] TwoFactorService twoFactor, CancellationToken ct) =>
		await twoFactor.StatusAsync(CurrentUserId, ct) is { } status ? Ok(status) : NotFound();

	/// <summary>A code within the session: critical actions work for the next 10 minutes.</summary>
	[Authorize(Policy = AuthPolicies.StaffOnly)]
	[HttpPost("2fa/verify")]
	[EnableRateLimiting(RateLimitPolicies.Credentials)]
	public async Task<ActionResult<AuthResponse>> VerifySession(TwoFactorCodeRequest req, CancellationToken ct)
	{
		var result = await auth.VerifySessionAsync(CurrentUserId, RefreshCookie, req.Code, ct);
		return result.Error is null ? Ok(result.Value) : SessionProblem(result);
	}

	/// <summary>
	/// Secret for a new authenticator app: first set-up, or a new phone (needs a fresh code). In use only after
	/// <c>2fa/confirm</c>.
	/// </summary>
	[Authorize(Policy = AuthPolicies.StaffSession)]
	[HttpPost("2fa/setup")]
	public async Task<ActionResult<TwoFactorSetup>> SetUpTwoFactor(CancellationToken ct)
	{
		if (await ReplacesWithoutFreshCodeAsync(ct)) return FreshCode.Problem();
		var result = await auth.BeginSetupAsync(CurrentUserId, RefreshCookie, ct);
		return result.Error is null ? Ok(result.Value) : SessionProblem(result);
	}

	/// <summary>Turns 2FA on with the app's first code; the other sessions end.</summary>
	[Authorize(Policy = AuthPolicies.StaffSession)]
	[HttpPost("2fa/confirm")]
	[EnableRateLimiting(RateLimitPolicies.Credentials)]
	public async Task<ActionResult<TwoFactorEnabled>> ConfirmTwoFactor(TwoFactorCodeRequest req, CancellationToken ct)
	{
		if (await ReplacesWithoutFreshCodeAsync(ct)) return FreshCode.Problem();
		var result = await auth.ConfirmSetupAsync(CurrentUserId, RefreshCookie, req.Code, ClientIp, ct);
		if (result.Error is not null) return SessionProblem(result);
		SetSessionCookie(result.Value.Session);
		return Ok(new TwoFactorEnabled(result.Value.Session.Response, result.Value.RecoveryCodes));
	}

	// swapping a working second factor is a critical action, the first set-up isn't
	private async Task<bool> ReplacesWithoutFreshCodeAsync(CancellationToken ct) =>
		!User.HasFreshCode() && await auth.HasTwoFactorAsync(CurrentUserId, ct);

	/// <summary>Ten new recovery codes; the old ones stop working.</summary>
	[Authorize(Policy = AuthPolicies.StaffOnly)]
	[HttpPost("2fa/recovery-codes")]
	[RequireFreshCode]
	public async Task<ActionResult<RecoveryCodesResponse>> NewRecoveryCodes(CancellationToken ct) =>
		Ok(new RecoveryCodesResponse(await auth.NewRecoveryCodesAsync(CurrentUserId, ct)));

	private static readonly ProblemTitles CodeTitles = new(NotFound: "Not found.", Invalid: "Code not accepted.");

	private ObjectResult SessionProblem<T>(ServiceResult<T> result) => result.Error == ServiceError.NotFound
		? Problem(statusCode: StatusCodes.Status401Unauthorized, title: "The session has ended. Log in again.")
		: this.ToProblem(result, CodeTitles);

	[HttpPost("refresh")]
	public async Task<ActionResult<AuthResponse>> Refresh(CancellationToken ct)
	{
		var result = await auth.RefreshAsync(RefreshCookie, ClientIp, ct);
		return result is null
			? Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid or expired refresh token.")
			: StartSession(result);
	}

	[HttpPost("logout")]
	public async Task<IActionResult> Logout(CancellationToken ct)
	{
		await auth.LogoutAsync(RefreshCookie, ct);
		EndSession();
		return NoContent();
	}

	[Authorize(Policy = AuthPolicies.StaffSession)]
	[HttpGet("me")]
	public async Task<ActionResult<UserInfo>> Me(CancellationToken ct)
	{
		var result = await auth.GetMeAsync(CurrentUserId, ct);
		return result is null ? NotFound() : Ok(result);
	}

	[Authorize(Policy = AuthPolicies.StaffSession)]
	[HttpPost("change-password")]
	[EnableRateLimiting(RateLimitPolicies.Credentials)]
	public async Task<IActionResult> ChangePassword(StaffChangePasswordRequest req, CancellationToken ct)
	{
		// keeping a temporary password would defeat the forced change
		if (req.NewPassword == req.CurrentPassword)
			return Problem(statusCode: StatusCodes.Status400BadRequest,
				title: "The new password must be different from the current one.");

		var success = await auth.ChangePasswordAsync(CurrentUserId, req.CurrentPassword, req.NewPassword, ct);
		if (!success)
			return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Current password is incorrect.");

		EndSession();
		return NoContent();
	}

	[Authorize(Policy = AuthPolicies.StaffOnly)]
	[HttpPost("profile")]
	public async Task<ActionResult<UserInfo>> UpdateProfile(UpdateProfileRequest req, CancellationToken ct)
	{
		var result = await auth.UpdateProfileAsync(CurrentUserId, req.DisplayName, ct);
		return result is null ? NotFound() : Ok(result);
	}
}
