using System.Text;
using System.Xml.Linq;
using api_backend.Models.Auth.JWT;
using api_backend.Models.Pages;
using api_backend.Services.Cms;
using api_backend.Services.Rendering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_backend.Controllers;

/// <summary>
/// <c>/robots.txt</c> and <c>/sitemap.xml</c> of the site (nginx maps them here unless the instance ships its own file).
/// URLs are absolute (<see cref="RendererOptions.PublicBaseUrl"/>), like the pages' canonical tags. Not part of the
/// OpenAPI contract (for crawlers, not for the generated client).
/// </summary>
[ApiController]
[Route("api/public")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Pages)]
[ApiExplorerSettings(IgnoreApi = true)]
public class SitemapController(AppDbContext db, CmsConfig cms, IOptions<RendererOptions> options) : ControllerBase
{
	private static readonly XNamespace Ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
	private static readonly XNamespace Xhtml = "http://www.w3.org/1999/xhtml";

	private string BaseUrl => options.Value.PublicBaseUrl.TrimEnd('/');

	// "/admin" alone is a prefix rule: it would also block a page /admin-tips. /api stays allowed (images)
	[HttpGet("robots.txt"), HttpHead("robots.txt")]
	public ContentResult Robots() => Content(
		$"User-agent: *\nDisallow: /admin$\nDisallow: /admin/\n\nSitemap: {BaseUrl}/sitemap.xml\n",
		"text/plain", Encoding.UTF8);

	/// <summary>
	/// Every published page and post; <c>lastmod</c> = last publish (saving the working copy changes nothing public).
	/// Localized site: one entry per language, each listing all of them as <c>hreflang</c> alternates (same as
	/// <c>head.ts</c>).
	/// </summary>
	[HttpGet("sitemap.xml"), HttpHead("sitemap.xml")]
	public async Task<ContentResult> Sitemap(CancellationToken ct)
	{
		var lang = cms.Site.Lang;
		var pages = await db.Pages.AsNoTracking()
			.Where(p => p.Status == PageStatus.Published)
			.OrderBy(p => p.Slug)
			.Select(p => new { p.Slug, p.PublishedAt })
			.ToListAsync(ct);

		var urlset = new XElement(Ns + "urlset");
		if (lang.IsLocalized)
			urlset.Add(new XAttribute(XNamespace.Xmlns + "xhtml", Xhtml));
		// a page whose slug became a language code is unreachable (/de = German home)
		foreach (var page in pages.Where(p => !lang.IsLocalized || !lang.Codes.Contains(p.Slug)))
		{
			var alternates = lang.IsLocalized
				? lang.Tags.Select(tag => Alternate(tag, PageUrl(page.Slug, CmsSiteLang.CodeOf(tag))))
					.Append(Alternate("x-default", PageUrl(page.Slug, lang.DefaultCode)))
					.ToList()
				: [];
			foreach (var code in lang.Codes)
				urlset.Add(new XElement(Ns + "url",
					new XElement(Ns + "loc", PageUrl(page.Slug, code)),
					page.PublishedAt is { } at ? new XElement(Ns + "lastmod", at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ")) : null,
					alternates));
		}
		return Content($"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n{urlset}\n", "application/xml", Encoding.UTF8);
	}

	private static XElement Alternate(string hreflang, string href) => new(Xhtml + "link",
		new XAttribute("rel", "alternate"), new XAttribute("hreflang", hreflang), new XAttribute("href", href));

	/// <summary><c>home</c> is <c>/</c>; other languages are prefixed (<c>/de</c>, <c>/de/about</c>).</summary>
	private string PageUrl(string slug, string code)
	{
		var prefix = code == cms.Site.Lang.DefaultCode ? "" : $"/{code}";
		return BaseUrl + (slug == "home" ? prefix.Length == 0 ? "/" : prefix : $"{prefix}/{slug}");
	}
}
