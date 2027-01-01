using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using api_backend.Models.Dto;
using api_backend.Services.Auth.TwoFactor;
using AwesomeAssertions;

namespace api_backend.Tests.Integration;

/// <summary>A staff member with an authenticator app, as the login tests need one.</summary>
internal sealed class StaffDevice(byte[] secret, string[] recoveryCodes)
{
	private long _lastStep = Totp.StepAt(DateTimeOffset.UtcNow);

	public string[] RecoveryCodes { get; } = recoveryCodes;

	/// <summary>A code not used yet: the next step's, which the server takes early (clock difference).</summary>
	public async Task<string> NextCodeAsync(CancellationToken ct)
	{
		_lastStep++;
		while (_lastStep > Totp.StepAt(DateTimeOffset.UtcNow) + 1) await Task.Delay(200, ct);
		return Totp.Code(secret, _lastStep);
	}

	public string CodeAt(DateTimeOffset time) => Totp.Code(secret, Totp.StepAt(time));
}

internal static class StaffTwoFactor
{
	private const string Base = "/api/auth/staff";

	public sealed record Session(AuthResponse Auth, string Cookie);

	public static async Task<HttpResponseMessage> SendAsync(
		this HttpClient client, HttpMethod method, string url, Session session, object? body, CancellationToken ct)
	{
		using var request = new HttpRequestMessage(method, url);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Auth.AccessToken);
		request.Headers.Add("Cookie", $"{AuthCookies.Name}={session.Cookie}");
		if (body is not null) request.Content = JsonContent.Create(body);
		return await client.SendAsync(request, ct);
	}

	public static async Task<(StaffLoginResponse Login, string? Cookie)> PasswordAsync(
		this HttpClient client, string email, string password, CancellationToken ct)
	{
		var response = await client.PostAsJsonAsync($"{Base}/login", new LoginRequest(email, password), ct);
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		return ((await response.Content.ReadFromJsonAsync<StaffLoginResponse>(ct))!, AuthCookies.RefreshTokenFrom(response));
	}

	/// <summary>First login of an account without 2FA: sets it up.</summary>
	public static async Task<(Session Session, StaffDevice Device)> EnrollAsync(
		this HttpClient client, string email, string password, CancellationToken ct)
	{
		var (login, cookie) = await client.PasswordAsync(email, password, ct);
		return await client.SetUpAsync(new Session(login.Session!, cookie!), ct);
	}

	public static async Task<(Session Session, StaffDevice Device)> SetUpAsync(
		this HttpClient client, Session session, CancellationToken ct)
	{
		var setup = await client.SendAsync(HttpMethod.Post, $"{Base}/2fa/setup", session, null, ct);
		setup.StatusCode.Should().Be(HttpStatusCode.OK);
		var secret = FromBase32((await setup.Content.ReadFromJsonAsync<TwoFactorSetup>(ct))!.Secret);
		var confirm = await client.SendAsync(HttpMethod.Post, $"{Base}/2fa/confirm", session,
			new { code = Totp.Code(secret, Totp.StepAt(DateTimeOffset.UtcNow)) }, ct);
		confirm.StatusCode.Should().Be(HttpStatusCode.OK, await confirm.Content.ReadAsStringAsync(ct));
		var enabled = (await confirm.Content.ReadFromJsonAsync<TwoFactorEnabled>(ct))!;
		return (new Session(enabled.Session, AuthCookies.RefreshTokenFrom(confirm)!), new StaffDevice(secret, enabled.RecoveryCodes));
	}

	public static Task<HttpResponseMessage> CodeAsync(
		this HttpClient client, string challenge, string code, CancellationToken ct) =>
		client.PostAsJsonAsync($"{Base}/login/verify", new VerifyLoginRequest(challenge, code), ct);

	private static byte[] FromBase32(string text)
	{
		var bits = string.Concat(text.Select(c =>
			Convert.ToString("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(c), 2).PadLeft(5, '0')));
		return Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
	}
}
