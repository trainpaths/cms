using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using api_backend.Models.Auth;
using api_backend.Models.Dto;
using api_backend.Services.Auth.JWT;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace api_backend.Tests.Integration;

/// <summary>Requests that want the same new tag, slug or handle at the same moment (two tabs, two editors).</summary>
public class WriteConflictTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
	private const int AtOnce = 4;
	private const int Rounds = 5;
	private static CancellationToken Ct => TestContext.Current.CancellationToken;
	private readonly HttpClient _client = factory.CreateCookielessClient();

	[Fact]
	public async Task SameNewTag_EveryPageGetsIt()
	{
		var token = await CreateStaffTokenAsync();
		var ids = new List<Guid>();
		for (var i = 0; i < AtOnce; i++)
		{
			var response = await SendAsync(HttpMethod.Post, "/api/pages", token, new JsonObject { ["title"] = $"Tagged {i}" });
			ids.Add((await response.Content.ReadFromJsonAsync<PageDetail>(Ct))!.Id);
		}
		for (var round = 0; round < Rounds; round++)
		{
			var tag = $"race{round}";
			var responses = await Task.WhenAll(ids.Select(id =>
				SendAsync(HttpMethod.Put, $"/api/pages/{id}", token, new JsonObject { ["tags"] = new JsonArray(tag) })));
			responses.Should().AllSatisfy(r => r.StatusCode.Should().Be(HttpStatusCode.OK));
		}
		var tags = await (await SendAsync(HttpMethod.Get, "/api/tags", token)).Content.ReadFromJsonAsync<List<TagUsage>>(Ct);
		tags.Should().Equal(new TagUsage($"race{Rounds - 1}", AtOnce));
	}

	[Fact]
	public async Task SameTitle_EveryPageGetsItsOwnSlug()
	{
		var token = await CreateStaffTokenAsync();
		for (var round = 0; round < Rounds; round++)
		{
			var responses = await AtOnceAsync("/api/pages", token, new JsonObject { ["title"] = $"Same title {round}" });
			responses.Should().AllSatisfy(r => r.StatusCode.Should().Be(HttpStatusCode.Created));
		}
	}

	[Theory]
	[InlineData("/api/pages", "slug")]
	[InlineData("/api/menus", "handle")]
	public async Task SameGivenName_OneWins_TheOthersGet409(string url, string field)
	{
		var token = await CreateStaffTokenAsync();
		for (var round = 0; round < Rounds; round++)
		{
			var responses = await AtOnceAsync(url, token, new JsonObject { ["title"] = "Wanted", [field] = $"wanted-{round}" });
			responses.Select(r => r.StatusCode).Order().Should()
				.Equal([HttpStatusCode.Created, .. Enumerable.Repeat(HttpStatusCode.Conflict, AtOnce - 1)]);
		}
	}

	private Task<HttpResponseMessage[]> AtOnceAsync(string url, string token, JsonObject body) =>
		Task.WhenAll(Enumerable.Range(0, AtOnce).Select(_ => SendAsync(HttpMethod.Post, url, token, body)));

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
		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		var staff = new Staff { TotpConfirmedAt = DateTimeOffset.UtcNow, Email = $"race-{Guid.NewGuid()}@test.com", PasswordHash = "x" };
		db.Staff.Add(staff);
		await db.SaveChangesAsync(Ct);
		return factory.Services.GetRequiredService<JwtTokenService>()
			.CreateAccessToken(staff.Id, staff.Email, "staff", ["staff"]).Token;
	}
}
