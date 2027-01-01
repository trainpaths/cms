using System.Globalization;
using System.Security.Claims;
using api_backend.Models.Auth.JWT;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace api_backend.Services.Auth.TwoFactor;

/// <summary>
/// Critical actions need a 2FA code entered in this session during the last <see cref="Lifetime"/>: an open or stolen
/// session alone must not be enough to take the site over or carry its data away.
/// </summary>
public static class FreshCode
{
	/// <summary>In the 403's <c>code</c>: the admin asks for a code and repeats the request.</summary>
	public const string ProblemCode = "two_factor_required";

	public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

	public static bool HasFreshCode(this ClaimsPrincipal user) =>
		long.TryParse(user.FindFirst(AuthClaims.TwoFactorAt)?.Value, CultureInfo.InvariantCulture, out var at)
		&& DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(at) <= Lifetime;

	public static ObjectResult Problem() => new(new ProblemDetails
	{
		Status = StatusCodes.Status403Forbidden,
		Title = "Code required.",
		Detail = "Enter a code from your authenticator app to do this.",
		Extensions = { ["code"] = ProblemCode },
	})
	{
		StatusCode = StatusCodes.Status403Forbidden,
	};
}

/// <summary>Refuses the action without a <see cref="FreshCode"/>. Runs after the policies, before the body is read.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequireFreshCodeAttribute : Attribute, IAuthorizationFilter
{
	public void OnAuthorization(AuthorizationFilterContext context)
	{
		if (context.Result is null && !context.HttpContext.User.HasFreshCode())
			context.Result = FreshCode.Problem();
	}
}
