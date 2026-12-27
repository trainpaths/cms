using api_backend.Models.Dto;
using api_backend.Models.Newsletter;
using api_backend.Models.Pages;
using api_backend.Services.Cms;
using api_backend.Services.Email;
using api_backend.Services.Pages;
using api_backend.Services.Rendering;
using api_backend.Services.Site;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_backend.Services.Newsletter;

/// <param name="Attempts">mails handed to the server, refused ones included</param>
/// <param name="Failed">mail server or renderer down: the rest waits</param>
/// <param name="NextDueAt">when there is something to do again; null = nothing planned</param>
public sealed record BatchOutcome(int Attempts, bool Failed, DateTimeOffset? NextDueAt);

/// <summary>
/// Sends what is due: at most one mail per subscriber and batch, over one server connection. A batch costs three round
/// trips (due subscribers, results, next due time) plus one when posts are announced; each email is rendered once per
/// language.
/// </summary>
public sealed class NewsletterMailer(
	AppDbContext db,
	CmsConfig cms,
	NewsletterCache cache,
	PublicCache publicCache,
	PublicPageService pages,
	SiteConfigService siteConfig,
	IRendererClient renderer,
	IEmailSender sender,
	IOptions<NewsletterOptions> options,
	IOptions<EmailOptions> emailOptions,
	ILogger<NewsletterMailer> logger)
{
	private static readonly TimeSpan RejectedRetry = TimeSpan.FromHours(12);
	private static readonly TimeSpan RejectedLimit = TimeSpan.FromDays(3);
	/// <summary>Signups never confirmed are deleted after this.</summary>
	private static readonly TimeSpan ConfirmLimit = TimeSpan.FromDays(7);

	/// <summary>Stands for the subscriber's token in a rendered email (URL-safe: survives escaping).</summary>
	private const string TokenPlaceholder = "NEWSLETTER-TOKEN";

	private readonly Dictionary<(string Kind, Guid? Id, string Lang), RenderedEmail> _rendered = [];

	private string BaseUrl => emailOptions.Value.LinkBaseUrl.TrimEnd('/');

	private NewsletterSql.Rules RulesOf(NewsletterContent content, DateTimeOffset now) => new(now,
		cms.Newsletter.Series ? content.Emails.Select(e => e.Id).ToArray() : [],
		cms.Newsletter.PostEmails && content.Settings.PostEmails,
		TimeSpan.FromDays(content.Settings.IntervalDays), options.Value.PostDelay);

	/// <summary>Works out everybody's next mail again.</summary>
	public async Task RescheduleAsync(CancellationToken ct) =>
		await NewsletterSql.RescheduleAsync(db, RulesOf(await cache.GetAsync(db, ct), DateTimeOffset.UtcNow), ct);

	private sealed record LivePost(Guid Id, string Slug, DateTimeOffset? PublishedAt);

	public async Task<BatchOutcome> SendDueAsync(CancellationToken ct)
	{
		var now = DateTimeOffset.UtcNow;
		var size = options.Value.BatchSize;
		var due = await db.NewsletterSubscribers.AsNoTracking()
			.Where(s => s.DueAt <= now).OrderBy(s => s.DueAt).Take(size).ToListAsync(ct);
		if (due.Count == 0)
			return new BatchOutcome(0, false, await NextDueAsync(ct));

		var content = await cache.GetAsync(db, ct);
		var rules = RulesOf(content, now);
		var postIds = rules.Posts ? due.SelectMany(s => s.PendingPosts).Distinct().ToArray() : [];
		var posts = postIds.Length == 0
			? []
			: await db.Pages.AsNoTracking()
				.Where(p => postIds.Contains(p.Id) && p.Status == PageStatus.Published)
				.Select(p => new LivePost(p.Id, p.Slug, p.PublishedAt))
				.ToDictionaryAsync(p => p.Id, ct);

		var results = new List<SendResult>();
		var expired = new List<Guid>();
		var (attempts, failed) = (0, false);
		IEmailSession? session = null;
		try
		{
			foreach (var subscriber in due)
			{
				if (subscriber is { ConfirmedAt: null, ConfirmSentAt: not null })
				{
					expired.Add(subscriber.Id);
					continue;
				}
				var (kind, id) = Next(subscriber, content, posts, rules);
				if (kind is null)
				{
					// e.g. the post was taken back, or the email deleted
					results.Add(new SendResult(subscriber.Id));
					continue;
				}
				var post = kind == "post" ? posts[id!.Value] : null;
				var mail = await ComposeAsync(kind, content.Emails.FirstOrDefault(e => e.Id == id), post, subscriber, ct);
				session ??= await sender.OpenAsync(ct);
				attempts++;
				try
				{
					await session.SendAsync(mail, ct);
				}
				catch (EmailRejectedException e)
				{
					results.Add(await RejectAsync(subscriber, expired, now, e.Message, ct));
					continue;
				}
				results.Add(new SendResult(subscriber.Id, kind == "series" ? id : null, post?.Id, Sent: true,
					ConfirmSent: kind == "confirm", DueAt: kind == "confirm" ? now + ConfirmLimit : null));
			}
		}
		// shutdown: what went out is still saved below
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			failed = true;
		}
		catch (Exception e)
		{
			logger.LogWarning("Newsletter: sending stopped, the rest is tried again: {Message}", e.Message);
			failed = true;
		}
		finally
		{
			if (session is not null)
				await session.DisposeAsync();
		}

		if (results.Count > 0)
			await SaveAsync(results, rules, ct);
		if (expired.Count > 0)
			await db.NewsletterSubscribers.Where(s => expired.Contains(s.Id) && s.ConfirmedAt == null)
				.ExecuteDeleteAsync(CancellationToken.None);
		if (attempts > 0)
			logger.LogInformation("Newsletter: sent {Count} email(s).", results.Count(r => r.Sent));
		return new BatchOutcome(attempts, failed,
			failed || due.Count == size ? now : await NextDueAsync(ct));
	}

	private Task<DateTimeOffset?> NextDueAsync(CancellationToken ct) =>
		db.NewsletterSubscribers.MinAsync(s => s.DueAt, ct);

	/// <summary>The mails are out: gives up only on shutdown, else they would be sent again.</summary>
	private async Task SaveAsync(List<SendResult> results, NewsletterSql.Rules rules, CancellationToken ct)
	{
		while (true)
		{
			try
			{
				await NewsletterSql.SaveAsync(db, results, rules, CancellationToken.None);
				return;
			}
			catch (Exception e) when (!ct.IsCancellationRequested)
			{
				logger.LogError(e, "Newsletter: saving what was sent failed, trying again.");
				await Task.Delay(TimeSpan.FromSeconds(5), CancellationToken.None);
			}
		}
	}

	/// <summary>Posts before the series; the same conditions as <see cref="NewsletterSql"/>'s due time.</summary>
	private static (string? Kind, Guid? Id) Next(NewsletterSubscriber s, NewsletterContent content,
		Dictionary<Guid, LivePost> posts, NewsletterSql.Rules rules)
	{
		if (s.ConfirmedAt is null)
			return ("confirm", null);
		foreach (var id in s.PendingPosts)
			if (posts.TryGetValue(id, out var post) && post.PublishedAt + rules.PostDelay <= rules.Now)
				return ("post", id);
		if (rules.Series.Length > 0 && (s.LastSeriesAt is null || s.LastSeriesAt + rules.Interval <= rules.Now)
			&& content.Emails.FirstOrDefault(e => !s.Received.Contains(e.Id)) is { } email)
			return ("series", email.Id);
		return (null, null);
	}

	/// <summary>
	/// Tried again later, given up after three days. A server refusing everybody (relaying denied) looks the same, so
	/// only if somebody else got a mail since.
	/// </summary>
	private async Task<SendResult> RejectAsync(NewsletterSubscriber s, List<Guid> expired, DateTimeOffset now, string reason,
		CancellationToken ct)
	{
		var since = s.RejectedSince ?? now;
		var givenUp = now - since >= RejectedLimit
			&& await db.NewsletterSubscribers.AnyAsync(other => other.LastSentAt > since, ct);
		logger.LogWarning("Newsletter: subscriber {Id} refused{GivenUp}: {Reason}", s.Id, givenUp ? ", given up" : "", reason);
		if (givenUp && s.ConfirmedAt is null)
			expired.Add(s.Id);
		return new SendResult(s.Id, GivenUp: givenUp, RejectedSince: since, DueAt: givenUp ? null : now + RejectedRetry);
	}

	private async Task<EmailMessage> ComposeAsync(string kind, NewsletterEmail? email, LivePost? post,
		NewsletterSubscriber s, CancellationToken ct)
	{
		// a language taken out of the config since
		var lang = cms.Site.Lang.Resolve(s.Lang);
		var key = (kind, email?.Id ?? post?.Id, lang);
		if (!_rendered.TryGetValue(key, out var rendered))
			_rendered[key] = rendered = await RenderAsync(kind, email, post, lang, ct);
		return Personal(rendered, s.Email, s.Token, unsubscribe: kind != "confirm");
	}

	private async Task<RenderedEmail> RenderAsync(string kind, NewsletterEmail? email, LivePost? post, string lang,
		CancellationToken ct)
	{
		var config = await publicCache.SiteConfigAsync(siteConfig, lang, ct);
		var site = BaseUrl + (lang == cms.Site.Lang.DefaultCode ? "" : $"/{lang}");
		var summary = post is null ? null : await SummaryAsync(post, lang, ct);
		return await renderer.RenderEmailAsync(new EmailState(kind, lang, BaseUrl, config, email?.Subject, email?.Body, summary,
			kind switch
			{
				"confirm" => $"{site}/newsletter-confirm?token={TokenPlaceholder}",
				"post" => $"{site}/{post!.Slug}",
				_ => null,
			},
			kind == "confirm" ? null : $"{site}/newsletter-unsubscribe?token={TokenPlaceholder}"), ct);
	}

	private async Task<PublicPostSummary> SummaryAsync(LivePost post, string lang, CancellationToken ct) =>
		(await publicCache.PostsAsync(pages, lang, ct)).FirstOrDefault(p => p.Slug == post.Slug)
		?? throw new InvalidOperationException($"Post {post.Slug} changed while it was being announced.");

	private EmailMessage Personal(RenderedEmail rendered, string to, string token, bool unsubscribe) => new(to,
		rendered.Subject, rendered.Text.Replace(TokenPlaceholder, token), rendered.Html.Replace(TokenPlaceholder, token),
		unsubscribe
			? new Dictionary<string, string>
			{
				// the button mail clients show themselves: POST = unsubscribed (RFC 8058)
				["List-Unsubscribe"] = $"<{BaseUrl}/api/public/newsletter/unsubscribe?token={token}>",
				["List-Unsubscribe-Post"] = "List-Unsubscribe=One-Click",
			}
			: null);

	/// <summary>One series email to the owner; its unsubscribe link leads nowhere.</summary>
	public async Task SendTestAsync(NewsletterEmail email, string to, CancellationToken ct)
	{
		var rendered = await RenderAsync("series", email, null, cms.Site.Lang.DefaultCode, ct);
		await sender.SendAsync(Personal(rendered with { Subject = $"[Test] {rendered.Subject}" }, to, "test", unsubscribe: true), ct);
	}
}
