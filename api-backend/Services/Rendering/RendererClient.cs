using System.Net.Http.Json;
using System.Text.Json;
using api_backend.Models.Dto;
using api_backend.Models.Pages;
using Microsoft.Extensions.Options;

namespace api_backend.Services.Rendering;

/// <summary>
/// What one public page renders from; mirrors <c>PublicState</c> in <c>frontend/src/public/state.ts</c>.
/// <see cref="Page"/> null = a customer screen (<see cref="PublicScreens"/> slug) or the not-found page.
/// <see cref="Lang"/> = language code the page renders in (URL prefix unless the default).
/// </summary>
/// <param name="Posts">every published post (newest first): post lists on any page render from it</param>
public record RenderState(string Slug, PublicPage? Page, PublicMenu? Menu, SiteConfigResponse? Config, string BaseUrl,
	string Lang, List<PublicPostSummary> Posts);

public record RenderResult(string Html, string Version);

/// <summary>
/// What one newsletter email renders from; mirrors <c>EmailState</c> in <c>frontend/src/newsletter/email.ts</c>. The same
/// result goes to every recipient of a language: <see cref="ActionUrl"/> and <see cref="UnsubscribeUrl"/> carry a
/// placeholder for the token.
/// </summary>
/// <param name="Kind"><c>series</c> (<see cref="Subject"/> + <see cref="Body"/>), <c>post</c> (<see cref="Post"/>) or
/// <c>confirm</c>: the last two get their texts from the locale files</param>
public record EmailState(string Kind, string Lang, string BaseUrl, SiteConfigResponse Config, string? Subject = null,
	RichTextNode? Body = null, PublicPostSummary? Post = null, string? ActionUrl = null, string? UnsubscribeUrl = null);

public record RenderedEmail(string Subject, string Html, string Text);

public interface IRendererClient
{
	bool Enabled { get; }
	Task<string> GetVersionAsync(CancellationToken ct);
	Task<RenderResult> RenderAsync(RenderState state, CancellationToken ct);
	Task<RenderedEmail> RenderEmailAsync(EmailState state, CancellationToken ct);
}

/// <summary>HTTP client for the frontend render service (<c>frontend/server/render-server.js</c>).</summary>
public sealed class HttpRendererClient(HttpClient http, IOptions<RendererOptions> options) : IRendererClient
{
	// same shape as the public API responses the client hydrates from
	private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

	public bool Enabled => !string.IsNullOrWhiteSpace(options.Value.BaseUrl);

	public async Task<string> GetVersionAsync(CancellationToken ct) =>
		(await http.GetStringAsync("version", ct)).Trim();

	public async Task<RenderResult> RenderAsync(RenderState state, CancellationToken ct)
	{
		using var response = await http.PostAsJsonAsync("render", state, Json, ct);
		response.EnsureSuccessStatusCode();
		var version = response.Headers.TryGetValues("X-Renderer-Version", out var values) ? values.First() : "";
		return new RenderResult(await response.Content.ReadAsStringAsync(ct), version);
	}

	public async Task<RenderedEmail> RenderEmailAsync(EmailState state, CancellationToken ct)
	{
		using var response = await http.PostAsJsonAsync("email", state, Json, ct);
		response.EnsureSuccessStatusCode();
		return (await response.Content.ReadFromJsonAsync<RenderedEmail>(Json, ct))!;
	}
}
