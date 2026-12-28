namespace api_backend.Services.Pages;

/// <summary>Address and internal name of an external post.</summary>
public static class ExternalLinks
{
	public const int MaxLength = 2000;
	private const string SlugPrefix = "external-";

	/// <summary>The trimmed address, or an error: only complete <c>http(s)</c> addresses (it becomes a link's <c>href</c>).</summary>
	public static (string? Value, string? Error) Normalize(string raw)
	{
		if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")
			|| uri.Host.Length == 0 || uri.UserInfo.Length > 0)
			return (null, "The link must be a complete web address (https://…).");
		// as stored: encoding makes it longer (ü = %C3%BC)
		return uri.AbsoluteUri.Length > MaxLength
			? (null, $"The link must be at most {MaxLength} characters.")
			: (uri.AbsoluteUri, null);
	}

	/// <summary>
	/// What a new page's slug is made from (title or given slug). External posts get a prefix: nobody opens their slug, so it
	/// must not take <c>/about-us</c> from a page.
	/// </summary>
	public static string SlugSource(string source, string? externalUrl) =>
		externalUrl is null || source.StartsWith(SlugPrefix, StringComparison.Ordinal) ? source : SlugPrefix + source;
}
