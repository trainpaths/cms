using System.Net;
using System.Text.Json.Nodes;
using AwesomeAssertions;

namespace api_backend.Tests.Integration;

public partial class RenderingTests
{
	[Fact]
	public async Task PostChanges_ReRenderOtherPages_WithThePostListInTheirState()
	{
		await using var site = await StartAsync();
		var (_, other) = await CreatePublishedAsync(site, "Lists posts");
		await WaitForAsync(site, $"/api/public/html/{other}", (_, body) => body.Contains("Lists posts") && !Marked(body));

		var create = await SendAsync(site, HttpMethod.Post, "/api/pages", new JsonObject { ["title"] = "Fresh post", ["kind"] = "post" });
		create.StatusCode.Should().Be(HttpStatusCode.Created);
		var id = (await create.Content.ReadAsStringAsync(Ct)).Split("\"id\":\"")[1].Split('"')[0];

		// publishing: every page's post list shows it
		site.Renderer.States.Clear();
		await SendAsync(site, HttpMethod.Put, $"/api/pages/{id}", new JsonObject { ["status"] = "published" });
		await WaitForStateAsync(site, s => s.Slug == other && s.Posts.Any(p => p.Title == "Fresh post" && p.Tags.Count == 0));

		// tags of a published post alone (no content change): re-rendered too
		site.Renderer.States.Clear();
		await SendAsync(site, HttpMethod.Put, $"/api/pages/{id}", new JsonObject { ["tags"] = new JsonArray("news") });
		await WaitForStateAsync(site, s => s.Slug == other && s.Posts.Any(p => p.Tags.Contains("news")));
	}

	[Fact]
	public async Task ExternalPost_IsInThePostListsOfOtherPages_ButNeverRendered_NorInTheSitemap()
	{
		await using var site = await StartAsync();
		var (_, other) = await CreatePublishedAsync(site, "Lists external posts");
		var create = await SendAsync(site, HttpMethod.Post, "/api/pages",
			new JsonObject { ["title"] = "Elsewhere", ["kind"] = "post", ["externalUrl"] = "https://example.com/x" });
		create.StatusCode.Should().Be(HttpStatusCode.Created);
		var post = JsonNode.Parse(await create.Content.ReadAsStringAsync(Ct))!;
		var (id, slug) = (post["id"]!.GetValue<string>(), post["slug"]!.GetValue<string>());

		site.Renderer.States.Clear();
		await SendAsync(site, HttpMethod.Put, $"/api/pages/{id}", new JsonObject { ["status"] = "published" });
		await WaitForStateAsync(site, s => s.Slug == other && s.Posts.Any(p => p.ExternalUrl == "https://example.com/x"));
		// the 404 page comes last: every page of that run is through
		await WaitForStateAsync(site, s => s.Slug == "not-found");
		site.Renderer.States.Should().NotContain(s => s.Slug == slug);
		(await SitemapAsync(site)).Should().NotContain(u => u.ToString().Contains($"/{slug}<"));
	}

	/// <summary>Polls what the fake renderer was asked to render until one state satisfies <paramref name="done"/>.</summary>
	private static async Task WaitForStateAsync(Site site, Func<Services.Rendering.RenderState, bool> done)
	{
		var deadline = DateTime.UtcNow.AddSeconds(15);
		while (!site.Renderer.States.Any(done))
		{
			if (DateTime.UtcNow > deadline)
				throw new TimeoutException($"rendered: {string.Join(", ", site.Renderer.States.Select(s => s.Slug))}");
			await Task.Delay(50, Ct);
		}
	}
}
