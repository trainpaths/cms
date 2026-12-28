using System.Text.RegularExpressions;
using api_backend.Models.Pages;

namespace api_backend.Services.Pages;

/// <summary>Limits of a page's title and meta, in the default language and translated.</summary>
public static partial class PageTexts
{
	public const int MaxTitleLength = 200;
	public const int MaxMetaTitleLength = 70;
	public const int MaxMetaDescriptionLength = 200;

	/// <summary>Longest translation source hash (the editor writes 8 hex digits).</summary>
	public const int MaxSourceHashLength = 16;

	[GeneratedRegex("^[a-z]{2,3}$")]
	private static partial Regex LanguageCode();

	/// <summary>Primary subtag: keys of block and page translations.</summary>
	public static bool IsLanguageCode(string code) => LanguageCode().IsMatch(code);

	/// <summary>The first text over its limit as a message, or null. Null texts = not sent, <paramref name="label"/> = " (de)".</summary>
	public static string? ValidateMeta(string? title, string? description, string label = "") =>
		TooLong(title, MaxMetaTitleLength, $"Meta title{label}")
		?? TooLong(description, MaxMetaDescriptionLength, $"Meta description{label}");

	private static string? TooLong(string? value, int max, string label) =>
		value?.Trim().Length > max ? $"{label} must be at most {max} characters." : null;

	/// <summary>
	/// Trimmed title/meta translations, entries without any text dropped, or the first error (code not a language code,
	/// text over the default fields' limits). Codes need not be configured: removing a language from the config and adding
	/// it back keeps its text.
	/// </summary>
	public static (Dictionary<string, PageTextTranslation> Value, string? Error) NormalizeTranslations(
		Dictionary<string, PageTextTranslation> raw)
	{
		var result = new Dictionary<string, PageTextTranslation>();
		foreach (var (code, value) in raw)
		{
			if (!IsLanguageCode(code))
				return (result, $"'{code}' is not a language code.");
			var text = new PageTextTranslation(value?.Title?.Trim() ?? "", value?.MetaTitle?.Trim() ?? "",
				value?.MetaDescription?.Trim() ?? "");
			if (value?.Sources is { } hashes)
			{
				// a source only next to a translated field
				var sources = new PageTextSources(text.Title.Length > 0 ? hashes.Title ?? "" : "",
					text.MetaTitle.Length > 0 ? hashes.MetaTitle ?? "" : "", text.MetaDescription.Length > 0 ? hashes.MetaDescription ?? "" : "");
				if (new[] { sources.Title, sources.MetaTitle, sources.MetaDescription }.Any(h => h.Length > MaxSourceHashLength))
					return (result, $"Translation sources ({code}) must be at most {MaxSourceHashLength} characters.");
				if (sources != new PageTextSources())
					text = text with { Sources = sources };
			}
			if (text.Title.Length > MaxTitleLength)
				return (result, $"Title ({code}) must be at most {MaxTitleLength} characters.");
			if (ValidateMeta(text.MetaTitle, text.MetaDescription, $" ({code})") is { } error)
				return (result, error);
			if (text with { Sources = null } != new PageTextTranslation())
				result[code] = text;
		}
		return (result, null);
	}
}
