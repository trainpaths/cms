using api_backend.Models.Newsletter;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Newsletter;

/// <summary>Emails of the series (in order) + owner settings. Shared between requests: treat as immutable.</summary>
public sealed record NewsletterContent(IReadOnlyList<NewsletterEmail> Emails, NewsletterSettings Settings)
{
	/// <summary>The first email of the series <paramref name="subscriber"/> hasn't had; null = had them all.</summary>
	public NewsletterEmail? NextFor(NewsletterSubscriber subscriber) =>
		Emails.FirstOrDefault(e => !subscriber.Received.Contains(e.Id));
}

/// <summary>
/// Keeps <see cref="NewsletterContent"/> in memory: a handful of rows read by every batch, changed only in the admin and by a
/// restore (<see cref="NewsletterSignal.Version"/>).
/// </summary>
public sealed class NewsletterCache(NewsletterSignal signal)
{
	private volatile Tuple<long, NewsletterContent>? _entry;

	public async Task<NewsletterContent> GetAsync(AppDbContext db, CancellationToken ct)
	{
		// read before loading: a change during the load leaves this entry outdated
		var version = signal.Version;
		if (_entry is { } entry && entry.Item1 == version)
			return entry.Item2;
		var emails = await db.NewsletterEmails.AsNoTracking().OrderBy(e => e.Position).ThenBy(e => e.Id).ToListAsync(ct);
		var settings = await db.NewsletterSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new NewsletterSettings();
		var content = new NewsletterContent(emails, settings);
		_entry = Tuple.Create(version, content);
		return content;
	}
}
