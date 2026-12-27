using api_backend.Models.Auth.JWT;
using api_backend.Models.Dto;
using api_backend.Services.Cms;
using api_backend.Services.Newsletter;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace api_backend.Controllers;

/// <summary>Newsletter signup and the links in its emails. 404 unless the instance config enables the newsletter.</summary>
[ApiController]
[Route("api/public/newsletter")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.General)]
[NewsletterGate]
public class PublicNewsletterController(NewsletterService newsletter) : ControllerBase
{
	/// <summary>Answers the same for new and known addresses.</summary>
	[HttpPost("subscribe")]
	[EnableRateLimiting(RateLimitPolicies.Newsletter)]
	public async Task<ActionResult<NewsletterSignupResult>> Subscribe(NewsletterSignupRequest req, CancellationToken ct)
	{
		var result = await newsletter.SignUpAsync(req, ct);
		return result.Error is null ? Ok(result.Value) : this.ToProblem(result, new ProblemTitles("Not found.", "Invalid email address."));
	}

	[HttpPost("confirm")]
	public async Task<NewsletterTokenResult> Confirm(NewsletterTokenRequest req, CancellationToken ct) =>
		await newsletter.ConfirmAsync(req.Token, ct);

	/// <summary>
	/// The unsubscribe page's button and the one mail clients show themselves (<c>List-Unsubscribe-Post</c>; their form body
	/// is ignored).
	/// </summary>
	[HttpPost("unsubscribe")]
	public async Task<NewsletterTokenResult> Unsubscribe([FromQuery] string token, CancellationToken ct) =>
		await newsletter.UnsubscribeAsync(token, ct);

	/// <summary>Mail clients without one-click open the same address: the page asks first (link scanners open it too).</summary>
	[HttpGet("unsubscribe")]
	[ApiExplorerSettings(IgnoreApi = true)]
	public IActionResult UnsubscribePage([FromQuery] string token) =>
		Redirect($"/newsletter-unsubscribe?token={Uri.EscapeDataString(token)}");
}
