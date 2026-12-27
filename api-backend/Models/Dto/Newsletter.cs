using api_backend.Models.Pages;

namespace api_backend.Models.Dto;

/// <summary>Public signup. <see cref="Website"/> is a honeypot: hidden in the form, only bots fill it.</summary>
public record NewsletterSignupRequest(string Email, string? Lang = null, string? Website = null);

/// <summary><see cref="ConfirmationNeeded"/>: a link in a first email has to be opened. The same for every address.</summary>
public record NewsletterSignupResult(bool ConfirmationNeeded);

public record NewsletterTokenRequest(string Token);

/// <summary><see cref="Found"/> false = unknown link: unsubscribed already, or never valid.</summary>
public record NewsletterTokenResult(bool Found);

/// <summary>
/// The admin tab without the subscribers. <see cref="Series"/>, <see cref="PostEmails"/>: parts the instance config leaves
/// on. <see cref="Delivers"/>: SMTP is set up (else nothing is sent).
/// </summary>
public record NewsletterOverview(List<NewsletterEmailItem> Emails, NewsletterSettingsDto Settings, int Subscribers,
	bool Series, bool PostEmails, bool Delivers);

public record NewsletterEmailItem(Guid Id, string Subject, RichTextNode Body, DateTimeOffset UpdatedAt);

public record SaveNewsletterEmailRequest(string Subject, RichTextNode? Body);

/// <summary>Every email's id in the new order.</summary>
public record OrderNewsletterEmailsRequest(List<Guid> Ids);

public record NewsletterSettingsDto(double IntervalDays, bool PostEmails);

public record NewsletterTestResult(string SentTo);

public record NewsletterSubscriberPage(List<NewsletterSubscriberItem> Items, int Total);

/// <param name="NextEmailId">the next email of the series; null = had them all</param>
/// <param name="Rejected">the mail server refuses the address; <paramref name="DueAt"/> = next try, null = given up</param>
public record NewsletterSubscriberItem(Guid Id, string Email, string Lang, DateTimeOffset CreatedAt, bool Confirmed,
	DateTimeOffset? LastSentAt, Guid? NextEmailId, bool Rejected, DateTimeOffset? DueAt);
