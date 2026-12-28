namespace api_backend.Services.Pages;

/// <summary>Address of an external post.</summary>
public static class ExternalLinks
{
	public const int MaxLength = 2000;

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
}
