namespace api_backend.Services.Newsletter;

/// <summary>Sending pace, section <c>Newsletter</c>. SMTP providers limit bursts: 40 a minute by default.</summary>
public class NewsletterOptions
{
	public const string SectionName = "Newsletter";

	public int BatchSize { get; set; } = 40;
	public int BatchIntervalSeconds { get; set; } = 60;

	/// <summary>A new post is announced this long after it was published: time to take it back.</summary>
	public int PostDelayMinutes { get; set; } = 5;

	public TimeSpan PostDelay => TimeSpan.FromMinutes(PostDelayMinutes);
}
