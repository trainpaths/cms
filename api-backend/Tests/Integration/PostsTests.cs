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
using api_backend.Services.Cms;
using api_backend.Services.Pages;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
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

		var posts = (await _client.GetFromJsonAsync<List<PublicPostSummary>>($"/api/public/posts?tag={tag.ToUpperInvariant()}", Ct))!;
		posts.Select(p => p.Title).Should().Equal("Newer post", "Older post");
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

	[Fact]
	public async Task ExternalPost_IsACardWithItsLink_WithoutAPage()
	{
		var token = await CreateStaffTokenAsync();
		var created = await CreateExternalAsync(token, " https://example.com/a?b=1&c=2 ");
		created.ExternalUrl.Should().Be("https://example.com/a?b=1&c=2");
		await PutAsync(token, created.Id, new JsonObject { ["metaDescription"] = "Card text", ["status"] = "published" });

		async Task<PublicPostSummary> Card() =>
			(await _client.GetFromJsonAsync<List<PublicPostSummary>>("/api/public/posts", Ct))!.Single(p => p.Slug == created.Slug);
		(await Card()).Should().BeEquivalentTo(new { ExternalUrl = "https://example.com/a?b=1&c=2", Description = "Card text" });
		(await _client.GetAsync($"/api/public/pages/{created.Slug}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await _client.GetAsync($"/api/public/html/{created.Slug}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);

		// a new link is content: live once published
		(await PutAsync(token, created.Id, new JsonObject { ["externalUrl"] = "https://example.com/new" }))
			.HasUnpublishedChanges.Should().BeTrue();
		(await Card()).ExternalUrl.Should().EndWith("c=2");
		(await PutAsync(token, created.Id, new JsonObject { ["status"] = "published" })).ExternalUrl.Should().Be("https://example.com/new");
		(await Card()).ExternalUrl.Should().Be("https://example.com/new");

		var copy = await (await SendAsync(HttpMethod.Post, $"{Base}/{created.Id}/duplicate", token)).Content.ReadFromJsonAsync<PageDetail>(Ct);
		copy!.ExternalUrl.Should().Be("https://example.com/new");
	}

	[Fact]
	public async Task ExternalPost_LeavesTheSlugOfItsTitleToPages()
	{
		var token = await CreateStaffTokenAsync();
		var title = $"About {Guid.NewGuid():N}";
		var slug = PageSlugs.Slugify(title);
		async Task<PageDetail> CreateAsync(string path, JsonObject body) =>
			path == Base
				? (await (await SendAsync(HttpMethod.Post, path, token, body)).Content.ReadFromJsonAsync<PageDetail>(Ct))!
				: (await (await SendAsync(HttpMethod.Post, path, token, body)).Content.ReadFromJsonAsync<ImportPageResult>(Ct))!.Page;

		var post = await CreateAsync(Base, new JsonObject { ["title"] = title, ["kind"] = "post", ["externalUrl"] = "https://example.com" });
		post.Slug.Should().Be($"external-{slug}");
		(await CreateAsync($"{Base}/import", new JsonObject
		{
			["title"] = title,
			["slug"] = slug,
			["kind"] = "post",
			["externalUrl"] = "https://example.com",
			["blocks"] = new JsonArray(),
		})).Slug.Should().Be($"external-{slug}-2");
		// the prefix isn't repeated
		(await (await SendAsync(HttpMethod.Post, $"{Base}/{post.Id}/duplicate", token)).Content.ReadFromJsonAsync<PageDetail>(Ct))!
			.Slug.Should().Be($"external-{slug}-3");
		(await CreateAsync(Base, new JsonObject { ["title"] = title })).Slug.Should().Be(slug);
	}

	[Fact]
	public async Task ExternalPost_KeepsItsDateWhenEdited_ANormalPostGetsTheNewOne()
	{
		var token = await CreateStaffTokenAsync();
		var publish = new JsonObject { ["status"] = "published" };
		var external = (await CreateExternalAsync(token, "https://example.com/dated")).Id;
		var normal = await CreatePostAsync(token, "Dated post");
		var (externalDate, normalDate) = ((await PutAsync(token, external, publish)).PublishedAt, (await PutAsync(token, normal, publish)).PublishedAt);

		var edit = new JsonObject { ["title"] = "Typo fixed", ["status"] = "published" };
		var edited = await PutAsync(token, external, edit);
		edited.PublishedAt.Should().BeCloseTo(externalDate!.Value, TimeSpan.FromMicroseconds(1)); // Postgres precision
		edited.HasUnpublishedChanges.Should().BeFalse();
		(await PutAsync(token, normal, edit)).PublishedAt.Should().BeAfter(normalDate!.Value);

		// taken back and published again: new
		await PutAsync(token, external, new JsonObject { ["status"] = "draft" });
		(await PutAsync(token, external, publish)).PublishedAt.Should().BeAfter(externalDate.Value);
	}

	[Fact]
	public async Task ExternalPost_LinkTooLongOnceEncoded_IsRejected()
	{
		var token = await CreateStaffTokenAsync();
		(await SendAsync(HttpMethod.Post, Base, token, new JsonObject
		{
			["title"] = "Long link",
			["kind"] = "post",
			["externalUrl"] = $"https://example.com/{new string('ü', 1000)}",
		})).StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	[Theory]
	[InlineData("")]
	[InlineData("example.com")]
	[InlineData("/about")]
	[InlineData("//example.com")]
	[InlineData("javascript:alert(1)")]
	[InlineData("https://user:pw@example.com/")]
	public async Task ExternalPost_TakesCompleteWebAddressesOnly(string url)
	{
		var token = await CreateStaffTokenAsync();
		(await SendAsync(HttpMethod.Post, Base, token, new JsonObject { ["title"] = "Bad link", ["kind"] = "post", ["externalUrl"] = url }))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		var post = await CreateExternalAsync(token, "https://example.com/");
		(await SendAsync(HttpMethod.Put, $"{Base}/{post.Id}", token, new JsonObject { ["externalUrl"] = url }))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	[Fact]
	public async Task ExternalOrNot_IsDecidedOnCreate_AndExternalPostsTakeNoBlocks()
	{
		var token = await CreateStaffTokenAsync();
		(await SendAsync(HttpMethod.Post, Base, token, new JsonObject { ["title"] = "Page", ["externalUrl"] = "https://example.com" }))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		var normal = await CreatePostAsync(token, "Normal post");
		(await SendAsync(HttpMethod.Put, $"{Base}/{normal}", token, new JsonObject { ["externalUrl"] = "https://example.com" }))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		var external = await CreateExternalAsync(token, "https://example.com");
		(await SendAsync(HttpMethod.Put, $"{Base}/{external.Id}", token, new JsonObject { ["blocks"] = Paragraphs("Text") }))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	private async Task<PageDetail> CreateExternalAsync(string token, string url)
	{
		var response = await SendAsync(HttpMethod.Post, Base, token,
			new JsonObject { ["title"] = "Elsewhere", ["kind"] = "post", ["externalUrl"] = url });
		response.StatusCode.Should().Be(HttpStatusCode.Created);
		return (await response.Content.ReadFromJsonAsync<PageDetail>(Ct))!;
	}

	[Fact]
	public async Task TextBlockOfAPost_ItsFirstParagraphIsTheCardText()
	{
		var token = await CreateStaffTokenAsync();
		var id = await CreatePostAsync(token, "Rich post");
		var slug = (await GetDetailAsync(token, id)).Slug;
		await PutAsync(token, id, new JsonObject { ["blocks"] = TextBlock(RichDoc("First version")), ["status"] = "published" });

		(await _client.GetFromJsonAsync<List<PublicPostSummary>>("/api/public/posts", Ct))!
			.Single(p => p.Slug == slug).Description.Should().Be("First version");
	}

	[Fact]
	public async Task CardTexts_PerLanguage_ComeFromTheExcerptsOfThePublish_FilledForOlderPosts()
	{
		var token = await CreateStaffTokenAsync();
		var blocks = TextBlock(RichDoc("Hello"));
		blocks[0]!["translations"] = new JsonObject { ["de"] = new JsonObject { ["text"] = RichDoc("Hallo") } };
		var id = await CreatePostAsync(token, "Excerpt post", blocks);
		await PutAsync(token, id, new JsonObject { ["status"] = "published" });
		await PutAsync(token, id, new JsonObject { ["blocks"] = TextBlock(RichDoc("Not live")) });

		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		var pages = scope.ServiceProvider.GetRequiredService<PublicPageService>();
		var counter = _factory.Services.GetRequiredService<QueryCounter>();
		var code = scope.ServiceProvider.GetRequiredService<CmsConfig>().Site.Lang.DefaultCode;
		async Task<string[]> Texts() => (await pages.GetPublishedPostsAsync([code, "de", "fr"], Ct))
			.Select(list => list.Value.Single(p => p.Title == "Excerpt post").Description).ToArray();

		counter.Reset();
		counter.TrackCaller();
		(await Texts()).Should().Equal("Hello", "Hallo", "Hello");
		counter.Log.Should().Contain("PublishedExcerpts").And.NotContain("PublishedBlocks");

		// published by an older version
		await db.Pages.Where(p => p.Id == id)
			.ExecuteUpdateAsync(set => set.SetProperty(p => p.PublishedExcerpts, (Dictionary<string, string>?)null), Ct);
		(await Texts()).Should().Equal("", "", "");
		await PostExcerpts.FillMissingAsync(db, Ct);
		(await Texts()).Should().Equal("Hello", "Hallo", "Hello");
	}

	[Fact]
	public async Task InvalidRichText_Is400_AndChangesNothing()
	{
		var token = await CreateStaffTokenAsync();
		var id = await CreatePostAsync(token, "Bad rich text");
		async Task<HttpStatusCode> Put(JsonNode text) =>
			(await SendAsync(HttpMethod.Put, $"{Base}/{id}", token, new JsonObject { ["blocks"] = TextBlock(text) })).StatusCode;

		(await Put(RichDoc("x", "javascript:alert(1)"))).Should().Be(HttpStatusCode.BadRequest);
		(await Put(JsonNode.Parse("""{ "type": "doc", "content": [{ "type": "image" }] }""")!)).Should().Be(HttpStatusCode.BadRequest);
		(await Put(JsonNode.Parse("""{ "type": "doc", "content": [{ "type": "paragraph", "attrs": { "style": "x" } }] }""")!))
			.Should().Be(HttpStatusCode.BadRequest);
		(await GetDetailAsync(token, id)).Blocks.Should().BeEmpty();
	}

	[Fact]
	public async Task RichTextInABlock_OnAPage_DraftAndLive_NoFalseUnpublishedChanges()
	{
		var token = await CreateStaffTokenAsync();
		var created = await SendAsync(HttpMethod.Post, Base, token, new JsonObject { ["title"] = "Page with a text" });
		var id = (await created.Content.ReadFromJsonAsync<PageDetail>(Ct))!.Id;
		// attribute keys in another order than jsonb keeps them
		static JsonArray Blocks(string text, string german) => new(new JsonObject
		{
			["id"] = "t",
			["name"] = "paragraph",
			["attributes"] = new JsonObject { ["textColor"] = "", ["text"] = RichDoc(text), ["blockWidth"] = "default" },
			["translations"] = new JsonObject { ["de"] = new JsonObject { ["text"] = RichDoc(german) } },
			["innerBlocks"] = new JsonArray(),
		});

		(await PutAsync(token, id, new JsonObject { ["blocks"] = Blocks("Hello", "Hallo"), ["status"] = "published" }))
			.HasUnpublishedChanges.Should().BeFalse();
		(await PutAsync(token, id, new JsonObject { ["blocks"] = Blocks("Hello", "Hallo") })).HasUnpublishedChanges.Should().BeFalse();
		(await PutAsync(token, id, new JsonObject { ["blocks"] = Blocks("Hello", "Guten Tag") })).HasUnpublishedChanges.Should().BeTrue();

		var slug = (await GetDetailAsync(token, id)).Slug;
		var live = (await _client.GetFromJsonAsync<PublicPage>($"/api/public/pages/{slug}", Ct))!.Blocks;
		PublicPageService.FirstParagraph(live).Should().Be("Hello");
		live[0].Translations.Should().BeNull();
	}

	private static JsonArray TextBlock(JsonNode text) => new(new JsonObject
	{
		["id"] = "t",
		["name"] = "paragraph",
		["attributes"] = new JsonObject { ["text"] = text },
		["innerBlocks"] = new JsonArray(),
	});

	private static JsonObject RichDoc(string text, string href = "/about") => new()
	{
		["type"] = "doc",
		["content"] = new JsonArray(new JsonObject
		{
			["type"] = "paragraph",
			["content"] = new JsonArray(new JsonObject
			{
				["type"] = "text",
				["text"] = text,
				["marks"] = new JsonArray(new JsonObject { ["type"] = "link", ["attrs"] = new JsonObject { ["href"] = href } }),
			}),
		}),
	};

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
		var staff = new Staff { TotpConfirmedAt = DateTimeOffset.UtcNow, Email = $"poster-{Guid.NewGuid()}@test.com", PasswordHash = hasher.Hash("password123") };
		db.Staff.Add(staff);
		await db.SaveChangesAsync(Ct);
		var tokens = _factory.Services.GetRequiredService<JwtTokenService>();
		return tokens.CreateAccessToken(staff.Id, staff.Email, "staff", ["staff"]).Token;
	}
}
