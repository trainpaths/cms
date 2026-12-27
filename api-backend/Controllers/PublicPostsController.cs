using api_backend.Models.Auth.JWT;
using api_backend.Models.Dto;
using api_backend.Models.Pages;
using api_backend.Services.Cms;
using api_backend.Services.Pages;
using api_backend.Services.Rendering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace api_backend.Controllers;

/// <summary>
/// Published posts as post lists show them (the public client gets them with its state; this is for the editor's
/// posts block and other clients).
/// </summary>
[ApiController]
[Route("api/public/posts")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Pages)]
public class PublicPostsController(PublicPageService pages, PublicCache cache, CmsConfig cms) : ControllerBase
{
	/// <summary>Newest first.</summary>
	/// <param name="lang">language code (unknown or missing → the default language)</param>
	/// <param name="tag">only posts with any of these tags (repeatable; normalized like stored tags)</param>
	/// <param name="limit">at most this many (1-100; missing = all)</param>
	[HttpGet]
	public async Task<ActionResult<List<PublicPostSummary>>> List([FromQuery] string? lang, [FromQuery] string[]? tag,
		[FromQuery] int? limit, CancellationToken ct)
	{
		if (limit is < 1 or > 100)
			return Problem(statusCode: 400, title: "Limit must be 1-100.");
		IEnumerable<PublicPostSummary> posts = await cache.PostsAsync(pages, cms.Site.Lang.Resolve(lang), ct);
		var tags = (tag ?? []).Select(Tag.Normalize).Where(t => t.Length > 0).ToHashSet();
		if (tags.Count > 0)
			posts = posts.Where(p => p.Tags.Any(tags.Contains));
		if (limit is { } max)
			posts = posts.Take(max);
		return Ok(posts.ToList());
	}
}
