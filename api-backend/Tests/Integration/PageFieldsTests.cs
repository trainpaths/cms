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

/// <summary>Instance page fields: validated, content (working copy + live snapshot), public, carried by duplicate/import.</summary>
public class PageFieldsTests : IClassFixture<ApiFactory>, IAsyncDisposable
{
	private readonly WebApplicationFactory<Program> _app;
	private readonly HttpClient _client;
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static readonly CmsConfig Cms = CmsConfigLoader.Parse("""
		{
			"pageFields": [
				{ "key": "footer", "label": "Kind", "type": "select", "group": "Footer",
				  "default": "rich", "postDefault": "slim",
				  "options": [{ "value": "rich", "label": "Rich" }, { "value": "slim", "label": "Slim" }] },
				{ "key": "footerText", "label": "Footer text" },
				{ "key": "footerImage", "label": "Footer image", "type": "image" },
				{ "key": "imageLeft", "label": "Image left", "type": "checkbox" }
			]
		}
		""");

	public PageFieldsTests(ApiFactory factory)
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
	public async Task Instance_ListsThePageFields()
	{
		var instance = await _client.GetFromJsonAsync<InstanceConfig>("/api/public/instance", Ct);
		instance!.PageFields.Select(f => f.Key).Should().Equal("footer", "footerText", "footerImage", "imageLeft");
		instance.PageFields[0].Options.Select(o => o.Value).Should().Equal("rich", "slim");
		(instance.PageFields[0].Default, instance.PageFields[0].PostDefault, instance.PageFields[0].Group)
			.Should().Be(("rich", "slim", "Footer"));
	}

	[Fact]
	public async Task Fields_AreValidated_SavedAsContent_AndLiveOncePublished()
	{
		var token = await CreateStaffTokenAsync();
		var image = await AddMediaAsync("Footer image");
		var created = await Send(HttpMethod.Post, "/api/pages", token, new JsonObject { ["title"] = "Fields page" });
		var page = (await created.Content.ReadFromJsonAsync<PageDetail>(Ct))!;
		page.Fields.Should().BeEmpty();

		(await Put(token, page.Id, new JsonObject { ["nope"] = "x" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await Put(token, page.Id, new JsonObject { ["footer"] = "fancy" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await Put(token, page.Id, new JsonObject { ["imageLeft"] = "1" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

		(await Send(HttpMethod.Put, $"/api/pages/{page.Id}", token, new JsonObject { ["status"] = "published" }))
			.StatusCode.Should().Be(HttpStatusCode.OK);
		var changed = await Put(token, page.Id, new JsonObject
		{
			["footer"] = "slim", ["footerText"] = " Hi ", ["footerImage"] = image.ToString(), ["imageLeft"] = "",
		});
		changed.StatusCode.Should().Be(HttpStatusCode.OK);
		(await changed.Content.ReadFromJsonAsync<PageSummary>(Ct))!.HasUnpublishedChanges.Should().BeTrue();

		var detail = (await (await Send(HttpMethod.Get, $"/api/pages/{page.Id}", token)).Content
			.ReadFromJsonAsync<PageDetail>(Ct))!;
		detail.Fields.Should().BeEquivalentTo(new Dictionary<string, string>
		{
			["footer"] = "slim", ["footerText"] = "Hi", ["footerImage"] = image.ToString(),
		});
		detail.Media.Should().Contain(m => m.Id == image);

		var live = await _client.GetFromJsonAsync<PublicPage>($"/api/public/pages/{page.Slug}", Ct);
		live!.Fields.Should().BeEmpty("not published yet");

		(await Send(HttpMethod.Put, $"/api/pages/{page.Id}", token, new JsonObject { ["status"] = "published" }))
			.StatusCode.Should().Be(HttpStatusCode.OK);
		live = await _client.GetFromJsonAsync<PublicPage>($"/api/public/pages/{page.Slug}", Ct);
		live!.Fields["footer"].Should().Be("slim");
		live.Media.Should().Contain(m => m.Id == image);

		// the live values again, in another order: no unpublished changes
		var same = await Put(token, page.Id, new JsonObject
		{
			["footerImage"] = image.ToString(), ["footerText"] = "Hi", ["footer"] = "slim",
		});
		(await same.Content.ReadFromJsonAsync<PageSummary>(Ct))!.HasUnpublishedChanges.Should().BeFalse();

		var copy = await Send(HttpMethod.Post, $"/api/pages/{page.Id}/duplicate", token);
		(await copy.Content.ReadFromJsonAsync<PageDetail>(Ct))!.Fields["footerText"].Should().Be("Hi");

		var imported = await Send(HttpMethod.Post, "/api/pages/import", token, new JsonObject
		{
			["title"] = "Imported",
			["blocks"] = new JsonArray(),
			["fields"] = new JsonObject { ["footer"] = "rich", ["otherSitesField"] = "x" },
		});
		imported.StatusCode.Should().Be(HttpStatusCode.Created);
		(await imported.Content.ReadFromJsonAsync<ImportPageResult>(Ct))!.Page.Fields
			.Should().BeEquivalentTo(new Dictionary<string, string> { ["footer"] = "rich" });
	}

	private Task<HttpResponseMessage> Put(string token, Guid id, JsonObject fields) =>
		Send(HttpMethod.Put, $"/api/pages/{id}", token, new JsonObject { ["fields"] = fields });

	private async Task<Guid> AddMediaAsync(string alt)
	{
		using var scope = _app.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		var id = Guid.NewGuid();
		db.MediaAssets.Add(new MediaAsset
		{
			Id = id,
			StorageKey = $"{id:N}.png",
			FileName = "field.png",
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
		var staff = new Staff { TotpConfirmedAt = DateTimeOffset.UtcNow, Email = $"fields-{Guid.NewGuid()}@test.com", PasswordHash = hasher.Hash("password123") };
		db.Staff.Add(staff);
		await db.SaveChangesAsync(Ct);
		var tokens = _app.Services.GetRequiredService<JwtTokenService>();
		return tokens.CreateAccessToken(staff.Id, staff.Email, "staff", ["staff"]).Token;
	}
}
