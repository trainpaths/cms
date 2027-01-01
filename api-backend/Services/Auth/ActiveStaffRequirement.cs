using api_backend.Models.Auth.JWT;
using Microsoft.AspNetCore.Authorization;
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
		if (await db.Staff.AnyAsync(s => s.Id == id && s.IsActive && !s.MustChangePassword && s.TotpConfirmedAt != null
				&& (role == null || s.StaffRoles.Any(sr => sr.Role.Name == role))))
			context.Succeed(requirement);
	}
}
