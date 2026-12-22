using System.Net;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using AwesomeAssertions;

namespace api_backend.Tests.Integration;

/// <summary>robots.txt and sitemap.xml.</summary>
public partial class RenderingTests
{
	private static readonly XNamespace SitemapNs = "http://www.sitemaps.org/schemas/sitemap/0.9";
	private static readonly XNamespace XhtmlNs = "http://www.w3.org/1999/xhtml";

	private static async Task<List<XElement>> SitemapAsync(Site site)
	{
		var response = await GetAsync(site, "/api/public/sitemap.xml");
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		response.Content.Headers.ContentType!.MediaType.Should().Be("application/xml");
		return XDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).Root!.Elements(SitemapNs + "url").ToList();
	}

	private static XElement? Entry(List<XElement> urls, string loc) =>
		urls.SingleOrDefault(u => u.Element(SitemapNs + "loc")!.Value == loc);

	/// <summary>The test host seeds no pages; the class shares one database, so it may be there already.</summary>
	private static async Task EnsureHomeAsync(Site site)
	{
		var created = await SendAsync(site, HttpMethod.Post, "/api/pages",
			new JsonObject { ["title"] = "Home", ["slug"] = "home" });
		if (created.StatusCode == HttpStatusCode.Conflict)
			return;
		created.StatusCode.Should().Be(HttpStatusCode.Created);
		var id = JsonNode.Parse(await created.Content.ReadAsStringAsync(Ct))!["id"]!.GetValue<string>();
		(await SendAsync(site, HttpMethod.Put, $"/api/pages/{id}", new JsonObject { ["status"] = "published" }))
			.StatusCode.Should().Be(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Robots_KeepsTheAdminOut_AndNamesTheSitemap()
	{
		await using var site = await StartAsync();
		var response = await GetAsync(site, "/api/public/robots.txt");
		response.Content.Headers.ContentType!.MediaType.Should().Be("text/plain");
		(await response.Content.ReadAsStringAsync(Ct)).Split('\n').Should().Contain(
			["User-agent: *", "Disallow: /admin$", "Disallow: /admin/", "Sitemap: https://site.test/sitemap.xml"]);
	}

	[Fact]
	public async Task Sitemap_ListsPublishedPagesAndPosts_NoDrafts()
	{
		await using var site = await StartAsync();
		await EnsureHomeAsync(site);
		var (id, slug) = await CreatePublishedAsync(site, "Listed");
		var post = $"r-{Guid.NewGuid():N}"[..16];
		var draft = $"r-{Guid.NewGuid():N}"[..16];
		foreach (var (s, kind, status) in new[] { (post, "post", "published"), (draft, "page", "draft") })
		{
			var created = await SendAsync(site, HttpMethod.Post, "/api/pages",
				new JsonObject { ["title"] = s, ["slug"] = s, ["kind"] = kind });
			created.StatusCode.Should().Be(HttpStatusCode.Created);
			var newId = JsonNode.Parse(await created.Content.ReadAsStringAsync(Ct))!["id"]!.GetValue<string>();
			if (status == "published")
				(await SendAsync(site, HttpMethod.Put, $"/api/pages/{newId}", new JsonObject { ["status"] = status }))
					.StatusCode.Should().Be(HttpStatusCode.OK);
		}

		var urls = await SitemapAsync(site);
		Entry(urls, "https://site.test/").Should().NotBeNull();
		Entry(urls, $"https://site.test/{post}").Should().NotBeNull();
		Entry(urls, $"https://site.test/{draft}").Should().BeNull();
		urls.Should().AllSatisfy(u => u.Elements(XhtmlNs + "link").Should().BeEmpty());
		var published = Entry(urls, $"https://site.test/{slug}")!.Element(SitemapNs + "lastmod")!.Value;
		DateTimeOffset.Parse(published).Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));

		// saving the working copy isn't public
		await Task.Delay(1100, Ct);
		await SendAsync(site, HttpMethod.Put, $"/api/pages/{id}", new JsonObject { ["title"] = "Changed" });
		Entry(await SitemapAsync(site), $"https://site.test/{slug}")!.Element(SitemapNs + "lastmod")!.Value
			.Should().Be(published);

		await SendAsync(site, HttpMethod.Put, $"/api/pages/{id}", new JsonObject { ["status"] = "draft" });
		Entry(await SitemapAsync(site), $"https://site.test/{slug}").Should().BeNull();
	}

	[Fact]
	public async Task Sitemap_LocalizedSite_ListsEveryLanguageWithAlternates()
	{
		await using var site = await StartAsync(cms: Localized);
		await EnsureHomeAsync(site);
		var (_, slug) = await CreatePublishedAsync(site, "Multi");

		var urls = await SitemapAsync(site);
		foreach (var path in new[] { "/", "/de", $"/{slug}", $"/de/{slug}", $"/it/{slug}" })
			Entry(urls, $"https://site.test{path}").Should().NotBeNull(path);
		Entry(urls, $"https://site.test/de/{slug}")!.Elements(XhtmlNs + "link")
			.Select(l => $"{l.Attribute("hreflang")!.Value} {l.Attribute("href")!.Value}").Should().Equal(
				$"en-US https://site.test/{slug}", $"de-CH https://site.test/de/{slug}",
				$"fr-CH https://site.test/fr/{slug}", $"it-CH https://site.test/it/{slug}",
				$"x-default https://site.test/{slug}");
	}
}
