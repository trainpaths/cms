using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using api_backend.Models.Auth;
using api_backend.Models.Dto;
using api_backend.Models.Media;
using api_backend.Services.Auth.JWT;
using api_backend.Services.Cms;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace api_backend.Tests.Integration;

/// <summary>
/// Footer variants: the instance's footers, the site-wide defaults per page kind and field values (site config), a
/// page's own choice and overrides (working copy + live snapshot).
/// </summary>
public class FootersTests : IClassFixture<ApiFactory>, IAsyncDisposable
{
	private readonly WebApplicationFactory<Program> _app;
	private readonly HttpClient _client;
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static readonly CmsConfig Cms = CmsConfigLoader.Parse("""
		{
			"footer": {
				"variants": [
					{
						"key": "rich", "label": "Rich",
						"fields": [
							{ "key": "text", "label": "Text" },
							{ "key": "image", "label": "Image", "type": "image" },
							{ "key": "imageLeft", "label": "Image left", "type": "checkbox" }
						]
					},
					{ "key": "slim", "label": "Slim" }
				],
				"posts": "slim"
			}
		}
		""");

	public FootersTests(ApiFactory factory)
	{
		_app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
		{
			s.RemoveAll<CmsConfig>();
			s.AddSingleton(Cms);
		}));
		_client = _app.CreateCookielessClient();
	}

	public async ValueTask DisposeAsync()
	{
		_client.Dispose();
		await _app.DisposeAsync();
		GC.SuppressFinalize(this);
	}

	[Fact]
	public async Task Instance_ListsTheFooters()
	{
		var instance = await _client.GetFromJsonAsync<InstanceConfig>("/api/public/instance", Ct);
		instance!.Footers.Select(f => f.Key).Should().Equal("rich", "slim");
		instance.Footers[0].Fields.Select(f => f.Type).Should().Equal(FooterFieldType.Text, FooterFieldType.Image,
			FooterFieldType.Checkbox);
	}

	[Fact]
	public async Task SiteConfig_SavesDefaultsAndValues_ValidatesThem_AndNullKeepsThem()
	{
		var token = await CreateStaffTokenAsync();
		var image = await AddMediaAsync("Footer image");

		(await PutConfig(token, Footer("", "", Values(text: "Hi")))).StatusCode.Should().Be(HttpStatusCode.OK);
		var fresh = await _client.GetFromJsonAsync<SiteConfigResponse>("/api/public/site-config", Ct);
		fresh!.Footer.Pages.Should().Be("rich", "no choice and no config default = the first footer");
		fresh.Footer.Posts.Should().Be("slim", "the config's default for posts");

		(await PutConfig(token, Footer("other", "", null))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await PutConfig(token, Footer("", "", Values(image: Guid.NewGuid().ToString())))).StatusCode
			.Should().Be(HttpStatusCode.BadRequest, "the image must be in the media library");
		(await PutConfig(token, Footer("", "", Values(imageLeft: "maybe")))).StatusCode.Should().Be(HttpStatusCode.BadRequest);

		var ok = await PutConfig(token, Footer("slim", "rich", Values(text: " Say hello ", image: image.ToString(), imageLeft: "true")));
		ok.StatusCode.Should().Be(HttpStatusCode.OK);
		var saved = (await ok.Content.ReadFromJsonAsync<SiteConfigResponse>(Ct))!.Footer;
		saved.Pages.Should().Be("slim");
		saved.Posts.Should().Be("rich");
		saved.Values["rich"].Should().BeEquivalentTo(new Dictionary<string, string>
		{
			["text"] = "Say hello", ["image"] = image.ToString(), ["imageLeft"] = "true",
		});
		saved.Media.Should().ContainSingle(m => m.Id == image && m.Alt == "Footer image");

		// a client that doesn't send the footer keeps it
		(await PutConfig(token, null)).StatusCode.Should().Be(HttpStatusCode.OK);
		var kept = await _client.GetFromJsonAsync<SiteConfigResponse>("/api/public/site-config", Ct);
		kept!.Footer.Pages.Should().Be("slim");
		kept.Footer.Values["rich"]["text"].Should().Be("Say hello");
		kept.Footer.Media.Should().ContainSingle(m => m.Id == image);
	}

	[Fact]
	public async Task Page_FooterChoiceAndOverrides_AreContent_PublishedWithTheSnapshot()
	{
		var token = await CreateStaffTokenAsync();
		var image = await AddMediaAsync("Page footer image");
		var created = await Send(HttpMethod.Post, "/api/pages", token, new JsonObject { ["title"] = "Footer page" });
		var page = (await created.Content.ReadFromJsonAsync<PageDetail>(Ct))!;
		page.Footer.Variant.Should().Be("", "a new page follows the site's default");
		page.Footer.Values.Should().BeEmpty();

		(await Send(HttpMethod.Put, $"/api/pages/{page.Id}", token, PageFooter("nope"))).StatusCode
			.Should().Be(HttpStatusCode.BadRequest);
		(await Send(HttpMethod.Put, $"/api/pages/{page.Id}", token, PageFooter("", Values(imageLeft: "1")))).StatusCode
			.Should().Be(HttpStatusCode.BadRequest);

		(await Send(HttpMethod.Put, $"/api/pages/{page.Id}", token, new JsonObject { ["status"] = "published" }))
			.StatusCode.Should().Be(HttpStatusCode.OK);
		var changed = await Send(HttpMethod.Put, $"/api/pages/{page.Id}", token,
			PageFooter("", Values(text: "Only here", image: image.ToString())));
		changed.StatusCode.Should().Be(HttpStatusCode.OK);
		(await changed.Content.ReadFromJsonAsync<PageSummary>(Ct))!.HasUnpublishedChanges.Should().BeTrue();

		var detail = (await (await Send(HttpMethod.Get, $"/api/pages/{page.Id}", token)).Content
			.ReadFromJsonAsync<PageDetail>(Ct))!;
		detail.Footer.Values["rich"]["text"].Should().Be("Only here");
		detail.Media.Should().Contain(m => m.Id == image);

		var live = await _client.GetFromJsonAsync<PublicPage>($"/api/public/pages/{page.Slug}", Ct);
		live!.Footer.Values.Should().BeEmpty("the override isn't published yet");

		(await Send(HttpMethod.Put, $"/api/pages/{page.Id}", token, new JsonObject { ["status"] = "published" }))
			.StatusCode.Should().Be(HttpStatusCode.OK);
		live = await _client.GetFromJsonAsync<PublicPage>($"/api/public/pages/{page.Slug}", Ct);
		live!.Footer.Variant.Should().Be("");
		live.Footer.Values["rich"]["text"].Should().Be("Only here");
		live.Media.Should().Contain(m => m.Id == image);

		var slim = await Send(HttpMethod.Put, $"/api/pages/{page.Id}", token, PageFooter("slim", Values(text: "Only here", image: image.ToString())));
		(await slim.Content.ReadFromJsonAsync<PageSummary>(Ct))!.HasUnpublishedChanges.Should().BeTrue();
		var back = await Send(HttpMethod.Put, $"/api/pages/{page.Id}", token, PageFooter("", Values(image: image.ToString(), text: "Only here")));
		(await back.Content.ReadFromJsonAsync<PageSummary>(Ct))!.HasUnpublishedChanges
			.Should().BeFalse("same choice and values as the live page, in another order");

		var copy = await Send(HttpMethod.Post, $"/api/pages/{page.Id}/duplicate", token);
		(await copy.Content.ReadFromJsonAsync<PageDetail>(Ct))!.Footer.Values["rich"]["text"].Should().Be("Only here");
	}

	private static JsonObject Values(string? text = null, string? image = null, string? imageLeft = null)
	{
		var fields = new JsonObject();
		if (text is not null) fields["text"] = text;
		if (image is not null) fields["image"] = image;
		if (imageLeft is not null) fields["imageLeft"] = imageLeft;
		return new JsonObject { ["rich"] = fields };
	}

	private static JsonObject Footer(string pages, string posts, JsonObject? values) =>
		new() { ["pages"] = pages, ["posts"] = posts, ["values"] = values ?? new JsonObject() };

	private static JsonObject PageFooter(string variant, JsonObject? values = null) =>
		new() { ["footer"] = new JsonObject { ["variant"] = variant, ["values"] = values ?? new JsonObject() } };

	private async Task<HttpResponseMessage> PutConfig(string token, JsonObject? footer)
	{
		var body = new JsonObject { ["fields"] = new JsonObject(), ["groups"] = new JsonObject() };
		if (footer is not null)
			body["footer"] = footer;
		return await Send(HttpMethod.Put, "/api/site-config", token, body);
	}

	private async Task<Guid> AddMediaAsync(string alt)
	{
		using var scope = _app.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		var id = Guid.NewGuid();
		db.MediaAssets.Add(new MediaAsset
		{
			Id = id,
			StorageKey = $"{id:N}.png",
			FileName = "footer.png",
			ContentType = "image/png",
			Size = 1,
			Alt = alt,
		});
		await db.SaveChangesAsync(Ct);
		return id;
	}

	private async Task<HttpResponseMessage> Send(HttpMethod method, string url, string token, JsonNode? body = null)
	{
		using var request = new HttpRequestMessage(method, url);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		if (body is not null)
			request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
		return await _client.SendAsync(request, Ct);
	}

	private async Task<string> CreateStaffTokenAsync()
	{
		using var scope = _app.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		var hasher = scope.ServiceProvider.GetRequiredService<PasswordHashService>();
		var staff = new Staff { Email = $"footer-{Guid.NewGuid()}@test.com", PasswordHash = hasher.Hash("password123") };
		db.Staff.Add(staff);
		await db.SaveChangesAsync(Ct);
		var tokens = _app.Services.GetRequiredService<JwtTokenService>();
		return tokens.CreateAccessToken(staff.Id, staff.Email, "staff", ["staff"]).Token;
	}
}
