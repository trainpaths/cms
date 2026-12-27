using api_backend.Models.Pages;

namespace api_backend.Models.Newsletter;

/// <summary>One email of the series: every subscriber gets each of them once, in <see cref="Position"/> order.</summary>
public class NewsletterEmail
{
	public Guid Id { get; set; } = Guid.NewGuid();
	public int Position { get; set; }
	public string Subject { get; set; } = string.Empty;
	public RichTextNode? Body { get; set; }
	public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// A newsletter address with everything that says what it gets next. <see cref="DueAt"/> is derived from the rest
/// (<c>NewsletterSql.DueAt</c>): sending only ever asks for rows whose time has come. Unsubscribing deletes the row.
/// </summary>
public class NewsletterSubscriber
{
	public Guid Id { get; set; } = Guid.NewGuid();
	public string Email { get; set; } = string.Empty;

	/// <summary>Key of the unsubscribe and confirm links in this address's mails.</summary>
	public string Token { get; set; } = string.Empty;

	/// <summary>Language code of the page the signup came from.</summary>
	public string Lang { get; set; } = string.Empty;

	public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

	/// <summary>Null = signup not confirmed yet (<c>newsletter.confirmSignup</c>): gets the confirm email only.</summary>
	public DateTimeOffset? ConfirmedAt { get; set; }
	public DateTimeOffset? ConfirmSentAt { get; set; }

	/// <summary>Ids of the series emails this address has had: moving, adding or deleting emails repeats and skips none.</summary>
	public Guid[] Received { get; set; } = [];

	/// <summary>Ids of new posts this address still has to hear about.</summary>
	public Guid[] PendingPosts { get; set; } = [];

	public DateTimeOffset? LastSeriesAt { get; set; }
	public DateTimeOffset? LastSentAt { get; set; }

	/// <summary>The mail server has been refusing the address since then; with <see cref="DueAt"/> null it was given up.</summary>
	public DateTimeOffset? RejectedSince { get; set; }

	/// <summary>When there is something to do for this address; null = nothing.</summary>
	public DateTimeOffset? DueAt { get; set; }
}

/// <summary>The owner's settings (single row, missing = these defaults).</summary>
public class NewsletterSettings
{
	public const int SingletonId = 1;

	public int Id { get; set; } = SingletonId;

	/// <summary>Days between two emails of the series.</summary>
	public double IntervalDays { get; set; } = 2;

	public bool PostEmails { get; set; } = true;
}

public static class NewsletterLimits
{
	public const int MaxSubjectLength = 200;
	public const int MaxEmailLength = 254;
	public const int MaxTokenLength = 100;
	public const int MaxIntervalDays = 365;
	public const int MaxEmails = 200;
}
