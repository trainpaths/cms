namespace api_backend.Services.Email;

/// <summary>
/// An email to be delivered by an <see cref="IEmailSender"/>: plain text, optionally with an HTML version of the same
/// content and extra headers (<c>List-Unsubscribe</c>).
/// </summary>
public record EmailMessage(string To, string Subject, string Body, string? Html = null,
	IReadOnlyDictionary<string, string>? Headers = null);
