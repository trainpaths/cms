using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using api_backend.Services.Cms;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Pages;

/// <summary>Slug rules (also for menu handles and config names: <see cref="IsKebabCase"/>) and free slugs for new pages.</summary>
public static partial class PageSlugs
{
	public const int MaxLength = 100;

	/// <summary>
	/// Slugs the public <c>/:slug</c> route can't use because the frontend or API owns the path: the customer screens
	/// (<see cref="Rendering.PublicScreens"/>; <c>user</c> = the account pages under it), the admin SPA's routes
	/// (<c>frontend/src/router/index.ts</c>) and the API's. Keep in sync with both.
	/// </summary>
	public static readonly HashSet<string> Reserved =
	[
		"login", "register", "forgot-password", "reset-password", "verify-email", "user",
		"newsletter-confirm", "newsletter-unsubscribe",
		"dashboard", "admin", "api", "health", "assets", "_diagnostics",
	];

	[GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
	private static partial Regex KebabCase();

	[GeneratedRegex("[^a-z0-9]+")]
	private static partial Regex NonSlugChars();

	/// <summary>Lowercase letters and digits in groups joined by single hyphens.</summary>
	public static bool IsKebabCase(string value) => KebabCase().IsMatch(value);

	/// <summary>The rules of every site; the first one broken as a message, or null.</summary>
	public static string? Validate(string slug)
	{
		if (slug.Length is 0 or > MaxLength)
			return $"Slug must be 1-{MaxLength} characters.";
		if (!IsKebabCase(slug))
			return "Slug may only contain lowercase letters, digits and single hyphens.";
		if (Reserved.Contains(slug))
			return $"Slug '{slug}' is reserved.";
		return null;
	}

	/// <summary>
	/// <see cref="Validate(string)"/> + the site's language codes on a localized site (URL prefixes: <c>/de</c> is the
	/// German home). <see cref="CmsConfigLoader"/> keeps codes and configured page slugs apart.
	/// </summary>
	public static string? Validate(string slug, CmsConfig cms) =>
		Validate(slug) ?? (IsLanguageCode(slug, cms) ? $"Slug '{slug}' is reserved." : null);

	private static bool IsLanguageCode(string slug, CmsConfig cms) =>
		cms.Site.Lang.IsLocalized && cms.Site.Lang.Codes.Contains(slug);

	/// <summary>"Hello Wörld!" → "hello-world".</summary>
	public static string Slugify(string text)
	{
		var decomposed = text.Normalize(NormalizationForm.FormD);
		var sb = new StringBuilder(decomposed.Length);
		foreach (var c in decomposed)
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
				sb.Append(c);
		}
		var slug = NonSlugChars().Replace(sb.ToString().ToLowerInvariant(), "-").Trim('-');
		if (slug.Length > MaxLength - 4)
			slug = slug[..(MaxLength - 4)].TrimEnd('-');
		return slug.Length == 0 ? "page" : slug;
	}

	/// <summary>A valid slug from <paramref name="source"/> (title or slug) that no page has: <c>-2</c>, <c>-3</c>… when taken.</summary>
	public static async Task<string> UniqueAsync(AppDbContext db, CmsConfig cms, string source, CancellationToken ct)
	{
		var baseSlug = Slugify(source);
		if (Reserved.Contains(baseSlug) || IsLanguageCode(baseSlug, cms))
			baseSlug += "-page";

		var taken = await db.Pages
			.Where(p => p.Slug == baseSlug || p.Slug.StartsWith(baseSlug + "-"))
			.Select(p => p.Slug)
			.ToListAsync(ct);
		if (!taken.Contains(baseSlug))
			return baseSlug;
		for (var i = 2; ; i++)
		{
			var candidate = $"{baseSlug}-{i}";
			if (!taken.Contains(candidate))
				return candidate;
		}
	}
}
