using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using api_backend.Models.Auth;
using api_backend.Models.Dto;
using api_backend.Services.Auth.JWT;
using api_backend.Services.Auth.TwoFactor;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Session = api_backend.Tests.Integration.StaffTwoFactor.Session;

namespace api_backend.Tests.Integration;

/// <summary>Two-factor login of staff: set-up, the two login steps, recovery codes, lockout, fresh codes, resets.</summary>
public class TwoFactorTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
	private const string Base = "/api/auth/staff";
	private const string Password = "password1234";
	private readonly HttpClient _client = factory.CreateCookielessClient();
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task WithoutTwoFactor_TheSessionOpensOnlyTheSetUp()
	{
		var email = await CreateAsync();
		var (login, cookie) = await _client.PasswordAsync(email, Password, Ct);
		login.Challenge.Should().BeNull();
		login.Session!.User.TwoFactorSetupRequired.Should().BeTrue();
		var before = new Session(login.Session, cookie!);

		foreach (var url in new[] { "/api/pages", "/api/backups", "/api/staff", $"{Base}/2fa" })
			(await Get(url, before)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
		(await Get($"{Base}/me", before)).StatusCode.Should().Be(HttpStatusCode.OK);
		// refreshing is no way around it
		var refreshed = await _client.PostWithRefreshCookieAsync($"{Base}/refresh", cookie, Ct);
		var after = new Session((await refreshed.Content.ReadFromJsonAsync<AuthResponse>(Ct))!, AuthCookies.RefreshTokenFrom(refreshed)!);
		(await Get("/api/pages", after)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

		var (session, device) = await _client.SetUpAsync(after, Ct);

		session.Auth.User.TwoFactorSetupRequired.Should().BeFalse();
		device.RecoveryCodes.Should().HaveCount(10).And.OnlyHaveUniqueItems();
		(await Get("/api/pages", session)).StatusCode.Should().Be(HttpStatusCode.OK);
		(await Get("/api/backups", session)).StatusCode.Should().Be(HttpStatusCode.OK);
		(await _client.PostWithRefreshCookieAsync($"{Base}/refresh", after.Cookie, Ct))
			.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "older sessions end");
		await using var scope = factory.Services.CreateAsyncScope();
		var staff = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Staff.SingleAsync(s => s.Email == email, Ct);
		staff.TotpSecret.Should().NotBeNull();
		staff.TotpPendingSecret.Should().BeNull();
	}

	[Fact]
	public async Task Login_NeedsPasswordAndCode_EachCodeWorksOnce()
	{
		var email = await CreateAsync();
		var (_, device) = await _client.EnrollAsync(email, Password, Ct);

		var (first, cookie) = await _client.PasswordAsync(email, Password, Ct);
		first.Session.Should().BeNull();
		cookie.Should().BeNull("there is no session yet");
		// the challenge is no token
		using var request = new HttpRequestMessage(HttpMethod.Get, $"{Base}/me");
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", first.Challenge);
		(await _client.SendAsync(request, Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

		var code = await device.NextCodeAsync(Ct);
		var verified = await _client.CodeAsync(first.Challenge!, $"{code[..3]} {code[3..]}", Ct);
		verified.StatusCode.Should().Be(HttpStatusCode.OK);
		AuthCookies.RefreshTokenFrom(verified).Should().NotBeNullOrEmpty();
		(await verified.Content.ReadFromJsonAsync<AuthResponse>(Ct))!.FreshCodeUntil.Should().BeAfter(DateTimeOffset.UtcNow);

		(await _client.CodeAsync(first.Challenge!, code, Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		var (second, _) = await _client.PasswordAsync(email, Password, Ct);
		// what the app still shows: refused, but no wrong guess
		(await Detail(await _client.CodeAsync(second.Challenge!, code, Ct))).Should().Contain("already used");
		await ChangeAsync(email, s => s.FailedCodes.Should().Be(0));
	}

	/// <summary>The password is checked before the account is locked: whatever ends the sessions in between must win.</summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Login_ThatOverlapsTheSetUpOrANewPassword_GetsNoSession(bool newPassword)
	{
		var email = await CreateAsync();
		var id = await IdAsync(email);
		await using var scope = factory.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		await using var tx = await db.Database.BeginTransactionAsync(Ct);
		var staff = await db.Staff.SingleAsync(s => s.Id == id, Ct);
		if (newPassword)
		{
			staff.PasswordHash = scope.ServiceProvider.GetRequiredService<PasswordHashService>().Hash("another-password");
		}
		else
		{
			staff.TotpSecret = scope.ServiceProvider.GetRequiredService<TwoFactorCrypto>().Protect(id, new byte[Totp.SecretBytes]);
			staff.TotpConfirmedAt = DateTimeOffset.UtcNow;
		}
		await db.SaveChangesAsync(Ct); // holds the row lock

		var login = _client.PostAsJsonAsync($"{Base}/login", new LoginRequest(email, Password), Ct);
		await WaitForLockAsync();
		await tx.CommitAsync(Ct);

		var response = await login;
		if (newPassword)
			response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		else
			(await response.Content.ReadFromJsonAsync<StaffLoginResponse>(Ct))!.Session.Should().BeNull("the code is needed now");
		(await db.RefreshTokens.AnyAsync(t => t.StaffId == id, Ct)).Should().BeFalse();
	}

	[Fact]
	public async Task Reset_ThatOverlapsTheSetUp_RemovesIt()
	{
		var (super, _) = await _client.EnrollAsync(await CreateAsync(), Password, Ct);
		var id = await IdAsync(await CreateAsync("staff"));
		await using var scope = factory.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		await using var tx = await db.Database.BeginTransactionAsync(Ct);
		var staff = await db.Staff.SingleAsync(s => s.Id == id, Ct);
		staff.TotpSecret = scope.ServiceProvider.GetRequiredService<TwoFactorCrypto>().Protect(id, new byte[Totp.SecretBytes]);
		staff.TotpConfirmedAt = DateTimeOffset.UtcNow;
		await db.SaveChangesAsync(Ct); // holds the row lock

		var reset = _client.SendAsync(HttpMethod.Delete, $"/api/staff/{id}/2fa", super, null, Ct);
		await WaitForLockAsync();
		await tx.CommitAsync(Ct);

		(await reset).StatusCode.Should().Be(HttpStatusCode.OK);
		await db.Entry(staff).ReloadAsync(Ct);
		staff.Should().BeEquivalentTo(new { TotpSecret = (string?)null, TotpConfirmedAt = (DateTimeOffset?)null });
	}

	[Fact]
	public async Task ChangePassword_ThatOverlapsAReset_LosesToIt()
	{
		var email = await CreateAsync();
		var (session, _) = await _client.EnrollAsync(email, Password, Ct);
		await using var scope = factory.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		await using var tx = await db.Database.BeginTransactionAsync(Ct);
		var staff = await db.Staff.SingleAsync(s => s.Email == email, Ct);
		var temporary = scope.ServiceProvider.GetRequiredService<PasswordHashService>().Hash("temporary-password");
		staff.PasswordHash = temporary;
		await db.SaveChangesAsync(Ct); // holds the row lock

		var change = _client.SendAsync(HttpMethod.Post, $"{Base}/change-password", session,
			new StaffChangePasswordRequest(Password, "another-password"), Ct);
		await WaitForLockAsync();
		await tx.CommitAsync(Ct);

		(await change).IsSuccessStatusCode.Should().BeFalse();
		await db.Entry(staff).ReloadAsync(Ct);
		staff.PasswordHash.Should().Be(temporary);
	}

	[Fact]
	public async Task NewPassword_EndsAccessTokensToo()
	{
		var email = await CreateAsync();
		var (session, _) = await _client.EnrollAsync(email, Password, Ct);
		await Task.Delay(1100, Ct); // tokens carry whole seconds

		(await _client.SendAsync(HttpMethod.Post, $"{Base}/change-password", session,
			new StaffChangePasswordRequest(Password, "another-password"), Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

		// 401, not 403: the browser tries to refresh
		(await Get("/api/pages", session)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		(await _client.SendAsync(HttpMethod.Post, $"{Base}/2fa/recovery-codes", session, null, Ct))
			.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		(await _client.SendAsync(HttpMethod.Post, $"{Base}/register", session, new { email = "thief@test.com", password = Password }, Ct))
			.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task RecoveryCode_LogsInOnce_AlsoWhenUsedInParallel()
	{
		var email = await CreateAsync();
		var (session, device) = await _client.EnrollAsync(email, Password, Ct);
		var challenges = new List<string>();
		for (var i = 0; i < 4; i++) challenges.Add((await _client.PasswordAsync(email, Password, Ct)).Login.Challenge!);

		var answers = await Task.WhenAll(challenges.Select(c => _client.CodeAsync(c, device.RecoveryCodes[0].ToUpperInvariant(), Ct)));

		answers.Count(a => a.StatusCode == HttpStatusCode.OK).Should().Be(1);
		(await Status(session)).RecoveryCodesLeft.Should().Be(9);

		var fresh = await _client.SendAsync(HttpMethod.Post, $"{Base}/2fa/recovery-codes", session, null, Ct);
		var codes = (await fresh.Content.ReadFromJsonAsync<RecoveryCodesResponse>(Ct))!.RecoveryCodes;
		(await Status(session)).RecoveryCodesLeft.Should().Be(10);
		var challenge = (await _client.PasswordAsync(email, Password, Ct)).Login.Challenge!;
		(await _client.CodeAsync(challenge, device.RecoveryCodes[1], Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await _client.CodeAsync(challenge, codes[1], Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
	}

	[Fact]
	public async Task WrongCodes_LockTheCodeStep_UntilTheTimeIsOver()
	{
		var email = await CreateAsync();
		var (session, device) = await _client.EnrollAsync(email, Password, Ct);
		var challenge = (await _client.PasswordAsync(email, Password, Ct)).Login.Challenge!;
		for (var i = 0; i < 4; i++)
			(await Detail(await _client.CodeAsync(challenge, "abcdef", Ct))).Should().Be("Wrong code.");
		// the right password in between doesn't start the count again
		challenge = (await _client.PasswordAsync(email, Password, Ct)).Login.Challenge!;
		(await Detail(await _client.CodeAsync(challenge, "abcdef", Ct))).Should().Be("Too many wrong codes. Try again in 1 min.");
		(await _client.CodeAsync(challenge, "abcdef", Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the login is over");

		var code = await device.NextCodeAsync(Ct);
		challenge = (await _client.PasswordAsync(email, Password, Ct)).Login.Challenge!;
		(await _client.CodeAsync(challenge, code, Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await Get("/api/pages", session)).StatusCode.Should().Be(HttpStatusCode.OK, "open sessions go on");

		await ChangeAsync(email, s => s.CodesLockedUntil = DateTimeOffset.UtcNow.AddSeconds(-1));
		(await _client.CodeAsync(challenge, code, Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
		await ChangeAsync(email, s => s.FailedCodes.Should().Be(0));
	}

	[Fact]
	public async Task WrongPasswords_LockStrangersOut_NotTheOwner()
	{
		var email = await CreateAsync();
		await _client.EnrollAsync(email, Password, Ct);
		for (var i = 0; i < 5; i++)
			(await _client.PostAsJsonAsync($"{Base}/login", new LoginRequest(email, "wrong-password"), Ct))
				.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		await ChangeAsync(email, s => s.PasswordLockedUntil.Should().BeAfter(DateTimeOffset.UtcNow));

		// the test client has no address, so it is a stranger
		(await _client.PostAsJsonAsync($"{Base}/login", new LoginRequest(email, Password), Ct))
			.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

		await using (var scope = factory.Services.CreateAsyncScope())
		{
			var auth = scope.ServiceProvider.GetRequiredService<api_backend.Services.Auth.StaffAuthService>();
			var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
			await db.RefreshTokens.Where(t => t.Staff!.Email == email)
				.ExecuteUpdateAsync(s => s.SetProperty(t => t.CreatedByIp, "2001:db8:1:2::1"), Ct);
			(await auth.LoginAsync(new LoginRequest(email, Password), "2001:db8:1:3::1", Ct)).Should().BeNull();
			(await auth.LoginAsync(new LoginRequest(email, Password), "2001:db8:1:2::9", Ct))!.Challenge.Should().NotBeNull();
		}
		await ChangeAsync(email, s => s.FailedPasswords.Should().Be(0));
	}

	[Fact]
	public async Task CriticalActions_NeedAFreshCode_TheRestDoesNot()
	{
		var email = await CreateAsync();
		var (session, device) = await _client.EnrollAsync(email, Password, Ct);
		var other = await CreateAsync("staff");
		var otherId = await IdAsync(other);
		// as 11 minutes later
		await using (var scope = factory.Services.CreateAsyncScope())
			await scope.ServiceProvider.GetRequiredService<AppDbContext>().RefreshTokens.Where(t => t.Staff!.Email == email)
				.ExecuteUpdateAsync(s => s.SetProperty(t => t.TwoFactorAt, DateTimeOffset.UtcNow.AddMinutes(-11)), Ct);
		var refreshed = await _client.PostWithRefreshCookieAsync($"{Base}/refresh", session.Cookie, Ct);
		session = new Session((await refreshed.Content.ReadFromJsonAsync<AuthResponse>(Ct))!, AuthCookies.RefreshTokenFrom(refreshed)!);

		var critical = new (HttpMethod, string, object?)[]
		{
			(HttpMethod.Get, "/api/backups/manual-20260101-000000.tar.gz", null),
			(HttpMethod.Delete, "/api/backups/manual-20260101-000000.tar.gz", null),
			(HttpMethod.Post, "/api/backups/upload", null),
			(HttpMethod.Post, "/api/backups/manual-20260101-000000.tar.gz/restore", null),
			(HttpMethod.Post, $"{Base}/register", new { email = "new@test.com", password = Password }),
			(HttpMethod.Put, $"/api/staff/{otherId}", new { isSuperAdmin = true }),
			(HttpMethod.Post, $"/api/staff/{otherId}/password", new { password = Password }),
			(HttpMethod.Delete, $"/api/staff/{otherId}/2fa", null),
			(HttpMethod.Post, $"{Base}/2fa/setup", null),
			(HttpMethod.Post, $"{Base}/2fa/confirm", new { code = "123456" }),
			(HttpMethod.Post, $"{Base}/2fa/recovery-codes", null),
		};
		foreach (var (method, url, body) in critical)
		{
			var refused = await _client.SendAsync(method, url, session, body, Ct);
			refused.StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
			(await refused.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString()
				.Should().Be("two_factor_required", url);
		}
		(await Get("/api/backups", session)).StatusCode.Should().Be(HttpStatusCode.OK);
		// the edit dialog sends the unchanged role along
		(await _client.SendAsync(HttpMethod.Put, $"/api/staff/{otherId}", session, new { displayName = "x", isSuperAdmin = false }, Ct))
			.StatusCode.Should().Be(HttpStatusCode.OK);

		(await _client.SendAsync(HttpMethod.Post, $"{Base}/2fa/verify", session, new { code = "abcdef" }, Ct))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		var verify = await _client.SendAsync(HttpMethod.Post, $"{Base}/2fa/verify", session,
			new { code = await device.NextCodeAsync(Ct) }, Ct);
		session = session with { Auth = (await verify.Content.ReadFromJsonAsync<AuthResponse>(Ct))! };
		foreach (var (method, url, body) in critical.Take(8))
			(await _client.SendAsync(method, url, session, body, Ct)).StatusCode.Should().NotBe(HttpStatusCode.Forbidden, url);

		// kept over a refresh
		refreshed = await _client.PostWithRefreshCookieAsync($"{Base}/refresh", session.Cookie, Ct);
		(await refreshed.Content.ReadFromJsonAsync<AuthResponse>(Ct))!.FreshCodeUntil.Should().BeAfter(DateTimeOffset.UtcNow);
	}

	[Fact]
	public async Task NewPhone_ReplacesTheOldOne_OnlyOnceConfirmed()
	{
		var email = await CreateAsync();
		var (session, old) = await _client.EnrollAsync(email, Password, Ct);
		(await _client.SendAsync(HttpMethod.Post, $"{Base}/2fa/setup", session, null, Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
		var challenge = (await _client.PasswordAsync(email, Password, Ct)).Login.Challenge!;
		(await _client.CodeAsync(challenge, await old.NextCodeAsync(Ct), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

		var (_, phone) = await _client.SetUpAsync(session, Ct);

		challenge = (await _client.PasswordAsync(email, Password, Ct)).Login.Challenge!;
		(await _client.CodeAsync(challenge, old.CodeAt(DateTimeOffset.UtcNow), Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await _client.CodeAsync(challenge, old.RecoveryCodes[0], Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await _client.CodeAsync(challenge, await phone.NextCodeAsync(Ct), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Reset_EndsEverything_AndTheNextLoginSetsItUpAgain(bool onTheServer)
	{
		var (super, _) = await _client.EnrollAsync(await CreateAsync(), Password, Ct);
		var email = await CreateAsync("staff");
		var (session, device) = await _client.EnrollAsync(email, Password, Ct);
		var challenge = (await _client.PasswordAsync(email, Password, Ct)).Login.Challenge!;

		if (onTheServer)
		{
			(await TwoFactorResetCommand.RunAsync(factory.AppConnectionString, "nobody@test.com", Ct)).Should().BeFalse();
			(await TwoFactorResetCommand.RunAsync(factory.AppConnectionString, email.ToUpperInvariant(), Ct)).Should().BeTrue();
		}
		else
		{
			var reset = await _client.SendAsync(HttpMethod.Delete, $"/api/staff/{await IdAsync(email)}/2fa", super, null, Ct);
			(await reset.Content.ReadFromJsonAsync<StaffUser>(Ct))!.TwoFactorEnabled.Should().BeFalse();
			(await _client.SendAsync(HttpMethod.Delete, $"/api/staff/{super.Auth.User.Id}/2fa", super, null, Ct))
				.StatusCode.Should().Be(HttpStatusCode.BadRequest, "not the own one");
		}

		(await Get("/api/pages", session)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
		// the old access token lives on for minutes: it must not be able to set up a phone of its own
		(await _client.SendAsync(HttpMethod.Post, $"{Base}/2fa/setup", session, null, Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		(await _client.CodeAsync(challenge, device.RecoveryCodes[0], Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		(await _client.PasswordAsync(email, Password, Ct)).Login.Session!.User.TwoFactorSetupRequired.Should().BeTrue();
	}

	[Fact]
	public async Task PasswordReset_EndsALoginWaitingForItsCode()
	{
		var (super, _) = await _client.EnrollAsync(await CreateAsync(), Password, Ct);
		var email = await CreateAsync("staff");
		var (_, device) = await _client.EnrollAsync(email, Password, Ct);
		var challenge = (await _client.PasswordAsync(email, Password, Ct)).Login.Challenge!;

		(await _client.SendAsync(HttpMethod.Post, $"/api/staff/{await IdAsync(email)}/password", super,
			new { password = "temporary-password" }, Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

		(await _client.CodeAsync(challenge, device.RecoveryCodes[0], Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		challenge = (await _client.PasswordAsync(email, "temporary-password", Ct)).Login.Challenge!;
		var login = await _client.CodeAsync(challenge, device.RecoveryCodes[0], Ct);
		(await login.Content.ReadFromJsonAsync<AuthResponse>(Ct))!.User.Should()
			.BeEquivalentTo(new { MustChangePassword = true, TwoFactorSetupRequired = false });
	}

	[Fact]
	public async Task TemporaryPassword_ComesBeforeTheSetUp()
	{
		var email = await CreateAsync();
		await ChangeAsync(email, s => s.MustChangePassword = true);
		var (login, cookie) = await _client.PasswordAsync(email, Password, Ct);
		(await _client.SendAsync(HttpMethod.Post, $"{Base}/2fa/setup", new Session(login.Session!, cookie!), null, Ct))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	[Fact]
	public async Task AnotherKey_MeansSettingItUpAgain()
	{
		var email = await CreateAsync();
		await _client.EnrollAsync(email, Password, Ct);
		await using var app = factory.WithWebHostBuilder(b => b.UseSetting("TwoFactor:Key", "another-key-another-key-another-key"));
		using var client = app.CreateCookielessClient();
		(await client.PasswordAsync(email, Password, Ct)).Login.Session!.User.TwoFactorSetupRequired.Should().BeTrue();
	}

	/// <summary>Until a request waits for the row lock this test holds.</summary>
	private async Task WaitForLockAsync()
	{
		await using var scope = factory.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		for (var i = 0; i < 100; i++)
		{
			if (await db.Database.SqlQuery<bool>($"""SELECT EXISTS (SELECT 1 FROM pg_locks WHERE NOT granted) AS "Value" """).SingleAsync(Ct))
				return;
			await Task.Delay(50, Ct);
		}
		throw new TimeoutException("No request waited for the lock.");
	}

	private Task<HttpResponseMessage> Get(string url, Session session) => _client.SendAsync(HttpMethod.Get, url, session, null, Ct);

	private async Task<TwoFactorStatus> Status(Session session) =>
		(await (await Get($"{Base}/2fa", session)).Content.ReadFromJsonAsync<TwoFactorStatus>(Ct))!;

	private static async Task<string?> Detail(HttpResponseMessage response)
	{
		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("detail").GetString();
	}

	private async Task<string> CreateAsync(string role = "super_admin")
	{
		await using var scope = factory.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		var staff = new Staff
		{
			Email = $"2fa-{Guid.NewGuid()}@test.com",
			PasswordHash = scope.ServiceProvider.GetRequiredService<PasswordHashService>().Hash(Password),
		};
		staff.StaffRoles.Add(new StaffRole { Staff = staff, Role = await db.Roles.SingleAsync(r => r.Name == role, Ct) });
		db.Staff.Add(staff);
		await db.SaveChangesAsync(Ct);
		return staff.Email;
	}

	private async Task<Guid> IdAsync(string email)
	{
		await using var scope = factory.Services.CreateAsyncScope();
		return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Staff.Where(s => s.Email == email).Select(s => s.Id).SingleAsync(Ct);
	}

	private async Task ChangeAsync(string email, Action<Staff> change)
	{
		await using var scope = factory.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		change(await db.Staff.SingleAsync(s => s.Email == email, Ct));
		await db.SaveChangesAsync(Ct);
	}
}
