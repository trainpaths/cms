using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using api_backend.Models.Auth;
using api_backend.Models.Dto;
using api_backend.Models.Media;
using api_backend.Models.Pages;
using api_backend.Services.Auth.JWT;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace api_backend.Tests.Integration;

/// <summary>Posts: pages with kind post, a hero image in the draft/live snapshot, and the public post list.</summary>
public class PostsTests : IClassFixture<ApiFactory>
{
	private const string Base = "/api/pages";
	private readonly ApiFactory _factory;
	private readonly HttpClient _client;
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public PostsTests(ApiFactory factory)
	{
		_factory = factory;
		_client = factory.CreateCookielessClient();
	}

	[Fact]
	public async Task CreatePost_KeepsKind_HeroResolvesAndCountsAsAnUnpublishedChange()
	{
		var token = await CreateStaffTokenAsync();
		var hero = await AddMediaAsync("Hero alt");
		var id = await CreatePostAsync(token, "First post");

		var list = await (await SendAsync(HttpMethod.Get, Base, token)).Content.ReadFromJsonAsync<List<PageSummary>>(Ct);
		list!.Should().Contain(p => p.Id == id && p.Kind == PageKind.Post);

		(await SendAsync(HttpMethod.Put, $"{Base}/{id}", token, new JsonObject { ["heroMediaId"] = hero.ToString() }))
			.StatusCode.Should().Be(HttpStatusCode.OK);
		var detail = await GetDetailAsync(token, id);
		detail.Kind.Should().Be(PageKind.Post);
		detail.HeroMediaId.Should().Be(hero);
		detail.Media.Should().ContainSingle(m => m.Id == hero && m.Alt == "Hero alt");

		var published = await PutAsync(token, id, new JsonObject { ["status"] = "published" });
		published.HasUnpublishedChanges.Should().BeFalse();

		// a hero change alone is a content change of the working copy
		var removed = await PutAsync(token, id, new JsonObject { ["heroMediaId"] = "" });
		removed.HasUnpublishedChanges.Should().BeTrue();
		var live = await _client.GetFromJsonAsync<PublicPage>($"/api/public/pages/{detail.Slug}", Ct);
		live!.Kind.Should().Be(PageKind.Post);
		live.HeroMediaId.Should().Be(hero);
		live.Media.Should().Contain(m => m.Id == hero);

		// putting the live hero back clears it again
		(await PutAsync(token, id, new JsonObject { ["heroMediaId"] = hero.ToString() })).HasUnpublishedChanges.Should().BeFalse();
	}

	[Fact]
	public async Task HeroImage_OnAPage_OrNotAMediaId_IsRejected()
	{
		var token = await CreateStaffTokenAsync();
		var page = await SendAsync(HttpMethod.Post, Base, token, new JsonObject { ["title"] = "Plain page" });
		var pageId = (await page.Content.ReadFromJsonAsync<PageDetail>(Ct))!.Id;
		(await SendAsync(HttpMethod.Put, $"{Base}/{pageId}", token, new JsonObject { ["heroMediaId"] = Guid.NewGuid().ToString() }))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);

		var postId = await CreatePostAsync(token, "Hero check");
		(await SendAsync(HttpMethod.Put, $"{Base}/{postId}", token, new JsonObject { ["heroMediaId"] = "nope" }))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	[Fact]
	public async Task PublicPosts_PublishedOnly_NewestFirst_WithDescriptionTagsAndTagFilter()
	{
		var token = await CreateStaffTokenAsync();
		var tag = $"t{Guid.NewGuid():N}"[..12];
		var hero = await AddMediaAsync("Card image");

		var older = await CreatePostAsync(token, "Older post", Paragraphs("", "First words."));
		await PutAsync(token, older, new JsonObject { ["tags"] = new JsonArray(tag, "other"), ["heroMediaId"] = hero.ToString() });
		await PutAsync(token, older, new JsonObject { ["status"] = "published" });
		var newer = await CreatePostAsync(token, "Newer post", Paragraphs("Ignored body"));
		await PutAsync(token, newer, new JsonObject { ["metaDescription"] = "Meta wins", ["tags"] = new JsonArray(tag) });
		await PutAsync(token, newer, new JsonObject { ["status"] = "published" });
		await CreatePostAsync(token, "Draft post");
		var page = await SendAsync(HttpMethod.Post, Base, token, new JsonObject { ["title"] = "Not a post" });
		var pageId = (await page.Content.ReadFromJsonAsync<PageDetail>(Ct))!.Id;
		await PutAsync(token, pageId, new JsonObject { ["tags"] = new JsonArray(tag), ["status"] = "published" });

		var posts = await _client.GetFromJsonAsync<List<PublicPostSummary>>($"/api/public/posts?tag={tag.ToUpperInvariant()}", Ct);
		posts!.Select(p => p.Title).Should().Equal("Newer post", "Older post");
		posts[0].Description.Should().Be("Meta wins");
		posts[0].Hero.Should().BeNull();
		posts[1].Description.Should().Be("First words.");
		posts[1].Hero!.Alt.Should().Be("Card image");
		posts[1].Tags.Should().Equal("other", tag);

		(await _client.GetFromJsonAsync<List<PublicPostSummary>>($"/api/public/posts?tag={tag}&limit=1", Ct))!
			.Should().ContainSingle(p => p.Title == "Newer post");
		(await _client.GetAsync("/api/public/posts?limit=0", Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

		// the public state carries the list too (shell, data-refresh)
		var state = await _client.GetFromJsonAsync<PublicStateResponse>("/api/public/state", Ct);
		state!.Posts.Should().Contain(p => p.Title == "Older post").And.NotContain(p => p.Title == "Draft post");

		// unpublished: gone from the list
		await PutAsync(token, newer, new JsonObject { ["status"] = "draft" });
		(await _client.GetFromJsonAsync<List<PublicPostSummary>>($"/api/public/posts?tag={tag}", Ct))!
			.Select(p => p.Title).Should().Equal("Older post");
	}

	[Fact]
	public async Task DuplicateAndImport_CarryKindAndHero()
	{
		var token = await CreateStaffTokenAsync();
		var hero = await AddMediaAsync("Dup hero");
		var id = await CreatePostAsync(token, "Original post");
		await PutAsync(token, id, new JsonObject { ["heroMediaId"] = hero.ToString() });

		var copy = await (await SendAsync(HttpMethod.Post, $"{Base}/{id}/duplicate", token)).Content.ReadFromJsonAsync<PageDetail>(Ct);
		copy!.Kind.Should().Be(PageKind.Post);
		copy.HeroMediaId.Should().Be(hero);

		var missing = Guid.NewGuid();
		var import = await SendAsync(HttpMethod.Post, $"{Base}/import", token, new JsonObject
		{
			["title"] = "Imported post",
			["blocks"] = new JsonArray(),
			["kind"] = "post",
			["heroMediaId"] = missing.ToString(),
		});
		import.StatusCode.Should().Be(HttpStatusCode.Created);
		var result = await import.Content.ReadFromJsonAsync<ImportPageResult>(Ct);
		result!.Page.Kind.Should().Be(PageKind.Post);
		result.MissingMediaIds.Should().Equal(missing);

		(await SendAsync(HttpMethod.Post, $"{Base}/import", token, new JsonObject
		{
			["title"] = "Page with hero",
			["blocks"] = new JsonArray(),
			["heroMediaId"] = hero.ToString(),
		})).StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	private static JsonArray Paragraphs(params string[] texts) => new(texts.Select((text, i) => (JsonNode)new JsonObject
	{
		["id"] = $"p{i}",
		["name"] = "paragraph",
		["attributes"] = new JsonObject { ["text"] = text },
		["innerBlocks"] = new JsonArray(),
	}).ToArray());

	private async Task<Guid> CreatePostAsync(string token, string title, JsonArray? blocks = null)
	{
		var response = await SendAsync(HttpMethod.Post, Base, token, new JsonObject
		{
			["title"] = title,
			["kind"] = "post",
			["blocks"] = blocks ?? new JsonArray(),
		});
		response.StatusCode.Should().Be(HttpStatusCode.Created);
		return (await response.Content.ReadFromJsonAsync<PageDetail>(Ct))!.Id;
	}

	private async Task<PageSummary> PutAsync(string token, Guid id, JsonObject body)
	{
		var response = await SendAsync(HttpMethod.Put, $"{Base}/{id}", token, body);
		response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
		return (await response.Content.ReadFromJsonAsync<PageSummary>(Ct))!;
	}

	private async Task<PageDetail> GetDetailAsync(string token, Guid id) =>
		(await (await SendAsync(HttpMethod.Get, $"{Base}/{id}", token)).Content.ReadFromJsonAsync<PageDetail>(Ct))!;

	private async Task<Guid> AddMediaAsync(string alt)
	{
		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		var id = Guid.NewGuid();
		db.MediaAssets.Add(new MediaAsset
		{
			Id = id,
			StorageKey = $"{id:N}.png",
			FileName = "hero.png",
			ContentType = "image/png",
			Size = 1,
			Alt = alt,
		});
		await db.SaveChangesAsync(Ct);
		return id;
	}

	private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string token, JsonNode? body = null)
	{
		using var request = new HttpRequestMessage(method, url);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		if (body is not null)
			request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
		return await _client.SendAsync(request, Ct);
	}

	private async Task<string> CreateStaffTokenAsync()
	{
		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		var hasher = scope.ServiceProvider.GetRequiredService<PasswordHashService>();
		var staff = new Staff { Email = $"poster-{Guid.NewGuid()}@test.com", PasswordHash = hasher.Hash("password123") };
		db.Staff.Add(staff);
		await db.SaveChangesAsync(Ct);
		var tokens = _factory.Services.GetRequiredService<JwtTokenService>();
		return tokens.CreateAccessToken(staff.Id, staff.Email, "staff", ["staff"]).Token;
	}
}
