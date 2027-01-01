using System.Globalization;
using api_backend.Models.Auth.JWT;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Auth;

/// <summary>
/// The staff account behind the token is still usable right now: not deleted, blocked or reset (password or 2FA), and still holds
/// <paramref name="Role"/> if one is given. Access tokens outlive such a change by up to 15 minutes, long enough to
/// deface the site or create a new account. Costs a primary key lookup per request.
/// </summary>
public sealed record ActiveStaffRequirement(string? Role = null) : IAuthorizationRequirement;

public class ActiveStaffHandler(AppDbContext db) : AuthorizationHandler<ActiveStaffRequirement>
{
	protected override async Task HandleRequirementAsync(
		AuthorizationHandlerContext context, ActiveStaffRequirement requirement)
	{
		if (!context.User.HasClaim(AuthClaims.UserType, AuthClaims.StaffUserType)) return;

		var id = context.User.GetUserId();
		var role = requirement.Role;
		var account = await db.Staff
			.Where(s => s.Id == id && s.IsActive && !s.MustChangePassword && s.TotpConfirmedAt != null
				&& (role == null || s.StaffRoles.Any(sr => sr.Role.Name == role)))
			.Select(s => new { s.SessionsEndedAt })
			.FirstOrDefaultAsync();
		if (account is null) return;

		// `iat` has whole seconds: a token of the same second counts as newer (the session that goes on after the 2FA set-up)
		var issuedAt = DateTimeOffset.FromUnixTimeSeconds(
			long.Parse(context.User.FindFirst("iat")!.Value, CultureInfo.InvariantCulture));
		if (issuedAt.AddSeconds(1) <= account.SessionsEndedAt)
			context.Fail(new SessionEndedReason(this));
		else
			context.Succeed(requirement);
	}
}

/// <summary>The account is fine, the access token is older than <see cref="Models.Auth.Staff.SessionsEndedAt"/>.</summary>
public sealed class SessionEndedReason(IAuthorizationHandler handler) : AuthorizationFailureReason(handler, "The session has ended.");

/// <summary>
/// Answers 401 instead of 403 when only the token is outdated: the browser then refreshes, which works in another tab of the
/// session that goes on and fails for everybody else.
/// </summary>
public class SessionEndedResultHandler : IAuthorizationMiddlewareResultHandler
{
	private readonly AuthorizationMiddlewareResultHandler _default = new();

	public Task HandleAsync(
		RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult result) =>
		result.AuthorizationFailure?.FailureReasons.Any(r => r is SessionEndedReason) == true
			? context.ChallengeAsync()
			: _default.HandleAsync(next, context, policy, result);
}
