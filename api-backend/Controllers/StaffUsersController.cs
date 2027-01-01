using api_backend.Models.Auth.JWT;
using api_backend.Models.Dto;
using api_backend.Services.Auth;
using api_backend.Services.Auth.TwoFactor;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace api_backend.Controllers;

/// <summary>Admin accounts, managed by super admins. New ones: <c>POST /api/auth/staff/register</c>.</summary>
[ApiController]
[Route("api/staff")]
[Authorize(Policy = AuthPolicies.SuperAdmin)]
[EnableRateLimiting(RateLimitPolicies.General)]
public class StaffUsersController(UserAdminService users) : ControllerBase
{
	private static readonly ProblemTitles Titles =
		new(NotFound: "Admin not found.", Invalid: "Not allowed.", Conflict: "Email already in use.");

	[HttpGet]
	public async Task<ActionResult<List<StaffUser>>> List(CancellationToken ct) => Ok(await users.ListStaffAsync(ct));

	/// <summary>Partial update; blocking or changing the role (needs a fresh 2FA code) ends the account's sessions.</summary>
	[HttpPut("{id:guid}")]
	public async Task<ActionResult<StaffUser>> Update(Guid id, UpdateStaffUserRequest req, CancellationToken ct)
	{
		if (req.IsSuperAdmin is { } superAdmin && !User.HasFreshCode() && await users.IsSuperAdminAsync(id, ct) != superAdmin)
			return FreshCode.Problem();

		var result = await users.UpdateStaffAsync(id, req, User.GetUserId(), ct);
		return result.Error is null ? Ok(result.Value) : this.ToProblem(result, Titles);
	}

	/// <summary>Sets a temporary password, which the admin must change at the next login.</summary>
	[HttpPost("{id:guid}/password")]
	[RequireFreshCode]
	public async Task<ActionResult<StaffUser>> SetPassword(Guid id, SetStaffPasswordRequest req, CancellationToken ct)
	{
		var result = await users.SetStaffPasswordAsync(id, req.Password, User.GetUserId(), ct);
		return result.Error is null ? Ok(result.Value) : this.ToProblem(result, Titles);
	}

	/// <summary>Takes the 2FA away (lost phone): it is set up again at the next login.</summary>
	[HttpDelete("{id:guid}/2fa")]
	[RequireFreshCode]
	public async Task<ActionResult<StaffUser>> ResetTwoFactor(Guid id, CancellationToken ct)
	{
		var result = await users.ResetTwoFactorAsync(id, User.GetUserId(), ct);
		return result.Error is null ? Ok(result.Value) : this.ToProblem(result, Titles);
	}

	[HttpDelete("{id:guid}")]
	public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
	{
		var result = await users.DeleteStaffAsync(id, User.GetUserId(), ct);
		return result.Error is null ? NoContent() : this.ToProblem(result, Titles);
	}
}
