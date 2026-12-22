using System.ComponentModel.DataAnnotations;
using api_backend.Models.Auth.JWT;
using api_backend.Models.Dto;
using api_backend.Services.Auth;
using api_backend.Services.Cms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace api_backend.Controllers;

/// <summary>
/// Customer logins of the public site: every admin can look them up and block them, only super admins delete them. 404
/// when the instance has no customer accounts.
/// </summary>
[ApiController]
[Route("api/customers")]
[Authorize(Policy = AuthPolicies.ActiveStaff)]
[EnableRateLimiting(RateLimitPolicies.General)]
[PublicAuthGate]
public class CustomersController(UserAdminService users) : ControllerBase
{
	private static readonly ProblemTitles Titles = new(NotFound: "Customer not found.", Invalid: "Not allowed.");

	/// <summary>Newest first; <c>search</c> matches part of the email or name.</summary>
	[HttpGet]
	public async Task<ActionResult<CustomerUserPage>> List(
		CancellationToken ct,
		[MaxLength(256)] string? search = null,
		[Range(1, 100_000)] int page = 1,
		[Range(1, 100)] int pageSize = 20) =>
		Ok(await users.ListCustomersAsync(search, page, pageSize, ct));

	/// <summary>Blocks or unblocks the login; blocking ends the customer's sessions.</summary>
	[HttpPut("{id:guid}")]
	public async Task<ActionResult<CustomerUser>> Update(Guid id, UpdateCustomerUserRequest req, CancellationToken ct)
	{
		var result = await users.SetCustomerActiveAsync(id, req.IsActive!.Value, ct);
		return result.Error is null ? Ok(result.Value) : this.ToProblem(result, Titles);
	}

	[HttpDelete("{id:guid}")]
	[Authorize(Policy = AuthPolicies.SuperAdmin)]
	public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
	{
		var result = await users.DeleteCustomerAsync(id, ct);
		return result.Error is null ? NoContent() : this.ToProblem(result, Titles);
	}
}
