using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using api_backend.Models.Auth;
using api_backend.Models.Auth.JWT;
using api_backend.Models.Dto;
using api_backend.Services.Auth.JWT;
using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace api_backend.Tests.Integration;

/// <summary>Profile → Users: admins managed by super admins, customer logins by every admin.</summary>
public class UserAdminTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
	private const string StaffBase = "/api/staff";
	private const string CustomerBase = "/api/customers";
	private const string Password = "password1234";

	private readonly HttpClient _client = factory.CreateCookielessClient();
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private sealed record Account(Guid Id, string Email, string Token);

	[Fact]
	public async Task StaffEndpoints_AreForSuperAdminsOnly()
	{
		var admin = await CreateStaffAsync();
		var other = await CreateStaffAsync();
		var customer = await RegisterCustomerAsync();

		foreach (var (method, url, body) in new (HttpMethod, string, object?)[]
				 {
					 (HttpMethod.Get, StaffBase, null),
					 (HttpMethod.Put, $"{StaffBase}/{other.Id}", new { isActive = false }),
					 (HttpMethod.Post, $"{StaffBase}/{other.Id}/password", new { password = "temporary-password" }),
					 (HttpMethod.Delete, $"{StaffBase}/{other.Id}/2fa", null),
					 (HttpMethod.Delete, $"{StaffBase}/{other.Id}", null),
				 })
		{
			(await SendAsync(method, url, null, body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
			(await SendAsync(method, url, admin.Token, body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
			(await SendAsync(method, url, customer.AccessToken, body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
		}
	}

	[Fact]
	public async Task ListStaff_ShowsRolesAndState()
	{
		var super = await CreateStaffAsync("super_admin");
		var admin = await CreateStaffAsync();

		var response = await SendAsync(HttpMethod.Get, StaffBase, super.Token);

		response.Headers.CacheControl!.NoStore.Should().BeTrue();
		var list = (await response.Content.ReadFromJsonAsync<List<StaffUser>>(Ct))!;
		list.Single(s => s.Id == super.Id).IsSuperAdmin.Should().BeTrue();
		list.Single(s => s.Id == admin.Id).Should().BeEquivalentTo(
			new { admin.Email, Roles = new[] { "staff" }, IsSuperAdmin = false, IsActive = true, MustChangePassword = false });
	}

	[Fact]
	public async Task UpdateStaff_ChangesOnlyWhatIsSent()
	{
		var super = await CreateStaffAsync("super_admin");
		var admin = await CreateStaffAsync();
		var email = $"Renamed-{Guid.NewGuid()}@Test.com";

		var renamed = await UpdateStaffAsync(super, admin.Id, new { email, displayName = " New Name " });
		renamed.Email.Should().Be(email.ToLowerInvariant());
		renamed.DisplayName.Should().Be("New Name");
		renamed.IsActive.Should().BeTrue();

		var cleared = await UpdateStaffAsync(super, admin.Id, new { displayName = "" });
		cleared.DisplayName.Should().BeNull();
		cleared.Email.Should().Be(renamed.Email);

		(await SendAsync(HttpMethod.Put, $"{StaffBase}/{admin.Id}", super.Token, new { email = super.Email }))
			.StatusCode.Should().Be(HttpStatusCode.Conflict);
		(await SendAsync(HttpMethod.Put, $"{StaffBase}/{Guid.NewGuid()}", super.Token, new { displayName = "x" }))
			.StatusCode.Should().Be(HttpStatusCode.NotFound);
	}

	[Fact]
	public async Task RoleChange_SwapsTheRole_KeepsOthers_AndEndsSessions()
	{
		var super = await CreateStaffAsync("super_admin");
		var admin = await CreateStaffAsync("staff", await CreateRoleAsync());
		var custom = (await ListStaffAsync(super)).Single(s => s.Id == admin.Id).Roles.Single(r => r != "staff");
		var refresh = await LoginAsync(admin.Email);

		var promoted = await UpdateStaffAsync(super, admin.Id, new { isSuperAdmin = true });
		promoted.Roles.Should().BeEquivalentTo("super_admin", custom);
		(await _client.PostWithRefreshCookieAsync("/api/auth/staff/refresh", refresh, Ct))
			.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

		var demoted = await UpdateStaffAsync(super, admin.Id, new { isSuperAdmin = false });
		demoted.Roles.Should().BeEquivalentTo("staff", custom);
	}

	[Fact]
	public async Task OwnAccount_CantBeLockedOut()
	{
		var super = await CreateStaffAsync("super_admin");
		var url = $"{StaffBase}/{super.Id}";

		(await SendAsync(HttpMethod.Put, url, super.Token, new { isActive = false })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await SendAsync(HttpMethod.Put, url, super.Token, new { isSuperAdmin = false })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await SendAsync(HttpMethod.Post, $"{url}/password", super.Token, new { password = "temporary-password" }))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await SendAsync(HttpMethod.Delete, url, super.Token)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

		// the edit dialog sends the unchanged values along
		(await UpdateStaffAsync(super, super.Id, new { displayName = "Me", isSuperAdmin = true, isActive = true }))
			.DisplayName.Should().Be("Me");
	}

	[Fact]
	public async Task BlockedOrDemotedSuperAdmin_LosesTheRightsAtOnce_DespiteALiveToken()
	{
		var super = await CreateStaffAsync("super_admin");
		var blocked = await CreateStaffAsync("super_admin");
		var demoted = await CreateStaffAsync("super_admin");
		var refresh = await LoginAsync(blocked.Email);
		await Task.Delay(1100, Ct); // tokens carry whole seconds

		await UpdateStaffAsync(super, blocked.Id, new { isActive = false });
		await UpdateStaffAsync(super, demoted.Id, new { isSuperAdmin = false });

		foreach (var token in new[] { blocked.Token, demoted.Token })
		{
			(await SendAsync(HttpMethod.Get, StaffBase, token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
			(await SendAsync(HttpMethod.Post, "/api/auth/staff/register", token,
				new StaffRegisterRequest($"new-{Guid.NewGuid()}@test.com", Password, null, null, ["super_admin"])))
				.StatusCode.Should().Be(HttpStatusCode.Forbidden);
		}
		(await SendAsync(HttpMethod.Get, CustomerBase, blocked.Token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
		(await SendAsync(HttpMethod.Get, CustomerBase, demoted.Token))
			.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "still an admin, but the session has ended");

		(await _client.PostWithRefreshCookieAsync("/api/auth/staff/refresh", refresh, Ct))
			.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		(await _client.PostAsJsonAsync("/api/auth/staff/login", new LoginRequest(blocked.Email, Password), Ct))
			.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Theory]
	[InlineData("blocked")]
	[InlineData("deleted")]
	[InlineData("reset")]
	public async Task RevokedAdmin_LosesTheEditorAtOnce_DespiteALiveToken(string how)
	{
		var super = await CreateStaffAsync("super_admin");
		var admin = await CreateStaffAsync();
		var create = await SendAsync(HttpMethod.Post, "/api/pages", admin.Token, new { title = "Before" });
		create.StatusCode.Should().Be(HttpStatusCode.Created);
		var page = (await create.Content.ReadFromJsonAsync<PageDetail>(Ct))!;

		var revoke = how switch
		{
			"blocked" => await SendAsync(HttpMethod.Put, $"{StaffBase}/{admin.Id}", super.Token, new { isActive = false }),
			"deleted" => await SendAsync(HttpMethod.Delete, $"{StaffBase}/{admin.Id}", super.Token),
			_ => await SendAsync(
				HttpMethod.Post, $"{StaffBase}/{admin.Id}/password", super.Token, new { password = "temporary-password" }),
		};
		revoke.IsSuccessStatusCode.Should().BeTrue();

		foreach (var (method, url, body) in new (HttpMethod, string, object?)[]
				 {
					 (HttpMethod.Get, "/api/pages", null),
					 (HttpMethod.Post, "/api/pages", new { title = "After" }),
					 (HttpMethod.Put, $"/api/pages/{page.Id}", new { title = "After" }),
					 (HttpMethod.Delete, $"/api/pages/{page.Id}", null),
					 (HttpMethod.Get, "/api/media", null),
					 (HttpMethod.Delete, $"/api/media/{Guid.NewGuid()}", null),
					 (HttpMethod.Post, "/api/menus", new { handle = "after" }),
					 (HttpMethod.Get, "/api/tags", null),
					 (HttpMethod.Put, "/api/site-config", new { fields = new { firmName = "After" }, groups = new { } }),
					 (HttpMethod.Post, "/api/auth/staff/profile", new { displayName = "After" }),
				 })
			(await SendAsync(method, url, admin.Token, body)).StatusCode
				.Should().Be(HttpStatusCode.Forbidden, $"{method} {url}");

		// other admins keep working, the page is untouched
		var kept = await SendAsync(HttpMethod.Get, $"/api/pages/{page.Id}", super.Token);
		(await kept.Content.ReadFromJsonAsync<PageDetail>(Ct))!.Title.Should().Be("Before");
	}

	[Fact]
	public async Task SetPassword_IsTemporary_AndEndsSessions()
	{
		var super = await CreateStaffAsync("super_admin");
		var admin = await CreateStaffAsync();
		var refresh = await LoginAsync(admin.Email);

		var response = await SendAsync(
			HttpMethod.Post, $"{StaffBase}/{admin.Id}/password", super.Token, new { password = "temporary-password" });

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		(await response.Content.ReadFromJsonAsync<StaffUser>(Ct))!.MustChangePassword.Should().BeTrue();
		(await _client.PostWithRefreshCookieAsync("/api/auth/staff/refresh", refresh, Ct))
			.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		var login = await _client.PostAsJsonAsync("/api/auth/staff/login", new LoginRequest(admin.Email, "temporary-password"), Ct);
		(await login.Content.ReadFromJsonAsync<StaffLoginResponse>(Ct))!.Session!.User.MustChangePassword.Should().BeTrue();
	}

	[Fact]
	public async Task DeleteStaff_KeepsTheirPages()
	{
		var super = await CreateStaffAsync("super_admin");
		var admin = await CreateStaffAsync();
		await LoginAsync(admin.Email);
		var created = await SendAsync(HttpMethod.Post, "/api/pages", admin.Token, new { title = $"Page {Guid.NewGuid()}" });
		created.EnsureSuccessStatusCode();
		var pageId = (await created.Content.ReadFromJsonAsync<PageDetail>(Ct))!.Id;

		(await SendAsync(HttpMethod.Delete, $"{StaffBase}/{admin.Id}", super.Token)).StatusCode.Should().Be(HttpStatusCode.NoContent);
		(await SendAsync(HttpMethod.Delete, $"{StaffBase}/{admin.Id}", super.Token)).StatusCode.Should().Be(HttpStatusCode.NotFound);

		await using var scope = factory.Services.CreateAsyncScope();
		var page = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Pages.SingleAsync(p => p.Id == pageId, Ct);
		page.CreatedById.Should().BeNull();
	}

	[Fact]
	public async Task Customers_AreBlockedByAdmins_AndDeletedBySuperAdmins()
	{
		var super = await CreateStaffAsync("super_admin");
		var admin = await CreateStaffAsync();
		var customer = (await RegisterCustomerAsync()).User;
		var url = $"{CustomerBase}/{customer.Id}";
		var login = new LoginRequest(customer.Email, Password);

		var blocked = await SendAsync(HttpMethod.Put, url, admin.Token, new { isActive = false });
		blocked.StatusCode.Should().Be(HttpStatusCode.OK);
		(await blocked.Content.ReadFromJsonAsync<CustomerUser>(Ct))!.IsActive.Should().BeFalse();
		(await _client.PostAsJsonAsync("/api/auth/customer/login", login, Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

		(await SendAsync(HttpMethod.Put, url, admin.Token, new { isActive = true })).StatusCode.Should().Be(HttpStatusCode.OK);
		(await _client.PostAsJsonAsync("/api/auth/customer/login", login, Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

		(await SendAsync(HttpMethod.Put, url, admin.Token, new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await SendAsync(HttpMethod.Delete, url, admin.Token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
		(await SendAsync(HttpMethod.Delete, url, super.Token)).StatusCode.Should().Be(HttpStatusCode.NoContent);
		(await SendAsync(HttpMethod.Put, url, admin.Token, new { isActive = true })).StatusCode.Should().Be(HttpStatusCode.NotFound);
	}

	[Fact]
	public async Task Customers_CanBeSearchedAndPaged()
	{
		var admin = await CreateStaffAsync();
		var key = Guid.NewGuid().ToString("N");
		for (var i = 0; i < 3; i++) await RegisterCustomerAsync($"{key}_{i}@test.com", $"Person {key}");
		// `_` must not act as a wildcard
		await RegisterCustomerAsync($"{key}x0@test.com");

		(await ListCustomersAsync(admin, $"search={key.ToUpperInvariant()}_")).Total.Should().Be(3);
		(await ListCustomersAsync(admin, $"search=person%20{key}")).Total.Should().Be(3);

		var first = await ListCustomersAsync(admin, $"search={key}_&pageSize=2");
		var second = await ListCustomersAsync(admin, $"search={key}_&pageSize=2&page=2");
		first.Items.Concat(second.Items).Select(c => c.Email)
			.Should().Equal($"{key}_2@test.com", $"{key}_1@test.com", $"{key}_0@test.com");
		second.Total.Should().Be(3);

		(await SendAsync(HttpMethod.Get, $"{CustomerBase}?pageSize=1000", admin.Token))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	[Fact]
	public async Task CustomerEndpoints_AreGone_WithoutPublicAuth_AndClosedToCustomers()
	{
		var super = await CreateStaffAsync("super_admin");
		var customer = await RegisterCustomerAsync();
		(await SendAsync(HttpMethod.Get, CustomerBase, customer.AccessToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
		(await SendAsync(HttpMethod.Get, CustomerBase, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

		await using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
			s.AddSingleton(ApiFactory.Cms with { PublicAuth = false })));
		using var client = app.CreateCookielessClient();
		(await SendAsync(HttpMethod.Get, CustomerBase, super.Token, client: client)).StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await SendAsync(HttpMethod.Get, StaffBase, super.Token, client: client)).StatusCode.Should().Be(HttpStatusCode.OK);
	}

	private async Task<HttpResponseMessage> SendAsync(
		HttpMethod method, string url, string? token, object? body = null, HttpClient? client = null)
	{
		using var request = new HttpRequestMessage(method, url);
		if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		if (body is not null) request.Content = JsonContent.Create(body);
		return await (client ?? _client).SendAsync(request, Ct);
	}

	private async Task<StaffUser> UpdateStaffAsync(Account actor, Guid id, object body)
	{
		var response = await SendAsync(HttpMethod.Put, $"{StaffBase}/{id}", actor.Token, body);
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		return (await response.Content.ReadFromJsonAsync<StaffUser>(Ct))!;
	}

	private async Task<List<StaffUser>> ListStaffAsync(Account actor) =>
		(await (await SendAsync(HttpMethod.Get, StaffBase, actor.Token)).Content.ReadFromJsonAsync<List<StaffUser>>(Ct))!;

	private async Task<CustomerUserPage> ListCustomersAsync(Account actor, string query)
	{
		var response = await SendAsync(HttpMethod.Get, $"{CustomerBase}?{query}", actor.Token);
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		return (await response.Content.ReadFromJsonAsync<CustomerUserPage>(Ct))!;
	}

	/// <summary>Logs a staff account in; returns its refresh token.</summary>
	private async Task<string> LoginAsync(string email)
	{
		var response = await _client.PostAsJsonAsync("/api/auth/staff/login", new LoginRequest(email, Password), Ct);
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		return AuthCookies.RefreshTokenFrom(response)!;
	}

	private async Task<AuthResponse> RegisterCustomerAsync(string? email = null, string? displayName = null)
	{
		var response = await _client.PostAsJsonAsync("/api/auth/customer/register",
			new RegisterRequest(email ?? $"customer-{Guid.NewGuid()}@test.com", Password, displayName), Ct);
		response.EnsureSuccessStatusCode();
		return (await response.Content.ReadFromJsonAsync<AuthResponse>(Ct))!;
	}

	private async Task<string> CreateRoleAsync()
	{
		await using var scope = factory.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		var role = new Role { Name = $"custom_{Guid.NewGuid():N}" };
		db.Roles.Add(role);
		await db.SaveChangesAsync(Ct);
		return role.Name;
	}

	private async Task<Account> CreateStaffAsync(params string[] roles)
	{
		if (roles.Length == 0) roles = ["staff"];
		await using var scope = factory.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		var staff = new Staff
		{
			TotpConfirmedAt = DateTimeOffset.UtcNow,
			Email = $"staff-{Guid.NewGuid()}@test.com",
			PasswordHash = scope.ServiceProvider.GetRequiredService<PasswordHashService>().Hash(Password),
		};
		foreach (var role in await db.Roles.Where(r => roles.Contains(r.Name)).ToListAsync(Ct))
			staff.StaffRoles.Add(new StaffRole { Staff = staff, Role = role });
		db.Staff.Add(staff);
		await db.SaveChangesAsync(Ct);

		var token = factory.Services.GetRequiredService<JwtTokenService>()
			.CreateAccessToken(staff.Id, staff.Email, AuthClaims.StaffUserType, roles, twoFactorAt: DateTimeOffset.UtcNow).Token;
		return new Account(staff.Id, staff.Email, token);
	}
}
