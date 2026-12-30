using api_backend.Models.Auth.JWT;
using api_backend.Models.Dto;
using api_backend.Services.Cms;
using api_backend.Services.Newsletter;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace api_backend.Controllers;

/// <summary>Admin → Newsletter. Staff only; 404 unless the instance config enables the newsletter.</summary>
[ApiController]
[Route("api/newsletter")]
[Authorize(Policy = AuthPolicies.StaffOnly)]
[EnableRateLimiting(RateLimitPolicies.Pages)]
[NewsletterGate]
public class NewsletterController(NewsletterService newsletter) : ControllerBase
{
	/// <summary>Formatting makes the JSON several times longer than the text (global limit: 64 KB).</summary>
	public const long MaxEmailBodyBytes = 512 * 1024;

	[HttpGet]
	public async Task<NewsletterOverview> Get(CancellationToken ct) => await newsletter.OverviewAsync(ct);

	[HttpPost("emails")]
	[RequestSizeLimit(MaxEmailBodyBytes)]
	public async Task<ActionResult<NewsletterEmailItem>> CreateEmail(SaveNewsletterEmailRequest req, CancellationToken ct)
	{
		var result = await newsletter.SaveEmailAsync(null, req, ct);
		return result.Error is null ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToProblem(result, EmailTitles);
	}

	[HttpPut("emails/{id:guid}")]
	[RequestSizeLimit(MaxEmailBodyBytes)]
	public async Task<ActionResult<NewsletterEmailItem>> UpdateEmail(Guid id, SaveNewsletterEmailRequest req, CancellationToken ct)
	{
		var result = await newsletter.SaveEmailAsync(id, req, ct);
		return result.Error is null ? Ok(result.Value) : this.ToProblem(result, EmailTitles);
	}

	[HttpDelete("emails/{id:guid}")]
	public async Task<IActionResult> DeleteEmail(Guid id, CancellationToken ct)
	{
		var result = await newsletter.DeleteEmailAsync(id, ct);
		return result.Error is null ? NoContent() : this.ToProblem(result, EmailTitles);
	}

	[HttpPut("emails/order")]
	public async Task<IActionResult> OrderEmails(OrderNewsletterEmailsRequest req, CancellationToken ct)
	{
		var result = await newsletter.ReorderAsync(req.Ids, ct);
		return result.Error is null ? NoContent() : this.ToProblem(result, EmailTitles);
	}

	/// <summary>Sends the email to the signed-in user.</summary>
	[HttpPost("emails/{id:guid}/test")]
	public async Task<ActionResult<NewsletterTestResult>> TestEmail(Guid id, CancellationToken ct)
	{
		var to = User.FindFirst("email")?.Value
			?? throw new InvalidOperationException("Staff token without an email claim.");
		var result = await newsletter.SendTestAsync(id, to, ct);
		return result.Error is null ? Ok(result.Value) : this.ToProblem(result, EmailTitles);
	}

	[HttpPut("settings")]
	public async Task<ActionResult<NewsletterSettingsDto>> SaveSettings(NewsletterSettingsDto req, CancellationToken ct)
	{
		var result = await newsletter.SaveSettingsAsync(req, ct);
		return result.Error is null ? Ok(result.Value) : this.ToProblem(result, new ProblemTitles("Not found.", "Invalid settings."));
	}

	[HttpGet("subscribers")]
	public async Task<NewsletterSubscriberPage> Subscribers(CancellationToken ct, [FromQuery] string? search = null,
		[FromQuery] int page = 1) => await newsletter.SubscribersAsync(search, page, ct);

	/// <summary>The whole list as a CSV file.</summary>
	[HttpGet("subscribers/export")]
	[ProducesResponseType(typeof(FileResult), StatusCodes.Status200OK, "text/csv")]
	public async Task<IActionResult> ExportSubscribers(CancellationToken ct) =>
		File(await newsletter.ExportSubscribersAsync(ct), "text/csv", "newsletter-subscribers.csv");

	[HttpDelete("subscribers/{id:guid}")]
	public async Task<IActionResult> DeleteSubscriber(Guid id, CancellationToken ct)
	{
		var result = await newsletter.DeleteSubscriberAsync(id, ct);
		return result.Error is null ? NoContent() : this.ToProblem(result, new ProblemTitles("Subscriber not found.", ""));
	}

	private static readonly ProblemTitles EmailTitles = new("Email not found.", "Invalid email.", "Not possible.");
}
