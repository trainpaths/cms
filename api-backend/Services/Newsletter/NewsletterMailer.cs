using System.Net;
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
	/// <summary>A mail the renderer can't render is tried again after this.</summary>
	private static readonly TimeSpan UnrenderableRetry = TimeSpan.FromHours(1);
	/// <summary>Signups never confirmed are deleted after this.</summary>
	private static readonly TimeSpan ConfirmLimit = TimeSpan.FromDays(7);

	/// <summary>Stands for the subscriber's token in a rendered email (URL-safe: survives escaping).</summary>
	private const string TokenPlaceholder = "NEWSLETTER-TOKEN";

	/// <summary>What a subscriber gets next.</summary>
	/// <param name="Name">for the log</param>
	private abstract record Mail(string Name)
	{
		/// <summary>The signup's link, before anything else.</summary>
		public sealed record Confirm() : Mail("confirm email");

		public sealed record Post(Guid Id, string Slug, DateTimeOffset? PublishedAt, string? ExternalUrl) : Mail($"post /{Slug}");

		public sealed record Series(NewsletterEmail Email) : Mail($"email {Email.Id}");
	}

	/// <summary>Null = the renderer can't render it.</summary>
	private readonly Dictionary<(Mail Mail, string Lang), RenderedEmail?> _rendered = [];

	private string BaseUrl => emailOptions.Value.LinkBaseUrl.TrimEnd('/');

	private NewsletterSql.Rules RulesOf(NewsletterContent content, DateTimeOffset now) => new(now,
		cms.Newsletter.Series ? content.Emails.Select(e => e.Id).ToArray() : [],
		cms.Newsletter.PostEmails && content.Settings.PostEmails,
		TimeSpan.FromDays(content.Settings.IntervalDays), options.Value.PostDelay);

	/// <summary>Works out everybody's next mail again.</summary>
	public async Task RescheduleAsync(CancellationToken ct) =>
		await NewsletterSql.RescheduleAsync(db, RulesOf(await cache.GetAsync(db, ct), DateTimeOffset.UtcNow), ct);

	public async Task<BatchOutcome> SendDueAsync(CancellationToken ct)
	{
		var now = DateTimeOffset.UtcNow;
		var size = options.Value.BatchSize;
		// somebody waits for a confirm email: not behind a mail to the whole list
		var due = await db.NewsletterSubscribers.AsNoTracking()
			.Where(s => s.DueAt <= now).OrderBy(s => s.ConfirmedAt != null).ThenBy(s => s.DueAt)
			.Take(size).ToListAsync(ct);
		if (due.Count == 0)
			return new BatchOutcome(0, false, await NextDueAsync(ct));

		var content = await cache.GetAsync(db, ct);
		var batch = new Batch(now, content, RulesOf(content, now));
		if (batch.Rules.Posts)
			batch.Posts = await LivePostsAsync(due, ct);
		await SendAsync(due, batch, ct);

		if (batch.Results.Count > 0)
			await SaveAsync(batch, ct);
		if (batch.Unrenderable.Count > 0)
			await db.NewsletterSubscribers.Where(s => batch.Unrenderable.Contains(s.Id))
				.ExecuteUpdateAsync(set => set.SetProperty(s => s.DueAt, now + UnrenderableRetry), CancellationToken.None);
		if (batch.Expired.Count > 0)
			await db.NewsletterSubscribers.Where(s => batch.Expired.Contains(s.Id) && s.ConfirmedAt == null)
				.ExecuteDeleteAsync(CancellationToken.None);
		if (batch.Attempts > 0)
			logger.LogInformation("Newsletter: sent {Count} email(s).", batch.Results.Count(r => r.Sent));
		return new BatchOutcome(batch.Attempts, batch.Failed,
			batch.Failed || due.Count == size ? now : await NextDueAsync(ct));
	}

	/// <summary>One batch under way: what it works with and what came of it.</summary>
	private sealed class Batch(DateTimeOffset now, NewsletterContent content, NewsletterSql.Rules rules)
	{
		public DateTimeOffset Now => now;
		public NewsletterContent Content => content;
		public NewsletterSql.Rules Rules => rules;

		/// <summary>The published ones among the posts still to announce.</summary>
		public Dictionary<Guid, Mail.Post> Posts { get; set; } = [];

		public List<SendResult> Results { get; } = [];

		/// <summary>Unconfirmed signups to delete.</summary>
		public List<Guid> Expired { get; } = [];

		/// <summary>Their mail can't be rendered: they wait, so the ones behind them get theirs.</summary>
		public List<Guid> Unrenderable { get; } = [];

		/// <summary>When anybody last got a mail; read once, when needed.</summary>
		public DateTimeOffset? LastSentAt { get; set; }
		public int Attempts { get; set; }
		public bool Failed { get; set; }
	}

	private async Task<Dictionary<Guid, Mail.Post>> LivePostsAsync(List<NewsletterSubscriber> due, CancellationToken ct)
	{
		var ids = due.SelectMany(s => s.PendingPosts).Distinct().ToArray();
		return ids.Length == 0
			? []
			: await db.Pages.AsNoTracking()
				.Where(p => ids.Contains(p.Id) && p.Status == PageStatus.Published)
				.Select(p => new Mail.Post(p.Id, p.Slug, p.PublishedAt, p.PublishedExternalUrl))
				.ToDictionaryAsync(p => p.Id, ct);
	}

	/// <summary>Fills <paramref name="batch"/>. Never throws: what went out has to be saved, also on shutdown.</summary>
	private async Task SendAsync(List<NewsletterSubscriber> due, Batch batch, CancellationToken ct)
	{
		IEmailSession? session = null;
		try
		{
			foreach (var subscriber in due)
			{
				if (subscriber is { ConfirmedAt: null, ConfirmSentAt: not null })
				{
					batch.Expired.Add(subscriber.Id);
					continue;
				}
				if (Next(subscriber, batch) is not { } mail)
				{
					// e.g. the post was taken back, or the email deleted
					batch.Results.Add(new SendResult(subscriber.Id));
					continue;
				}
				if (await ComposeAsync(mail, subscriber, ct) is not { } message)
				{
					batch.Unrenderable.Add(subscriber.Id);
					continue;
				}
				session ??= await sender.OpenAsync(ct);
				batch.Attempts++;
				try
				{
					await session.SendAsync(message, ct);
				}
				catch (EmailRejectedException e)
				{
					batch.Results.Add(await RejectAsync(subscriber, batch, e.Message, ct));
					continue;
				}
				batch.Results.Add(Sent(subscriber.Id, mail, batch.Now));
			}
		}
		// shutdown: what went out is still saved
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			batch.Failed = true;
		}
		catch (Exception e)
		{
			logger.LogWarning("Newsletter: sending stopped, the rest is tried again: {Message}", e.Message);
			batch.Failed = true;
		}
		finally
		{
			if (session is not null)
				await session.DisposeAsync();
		}
	}

	private static SendResult Sent(Guid subscriber, Mail mail, DateTimeOffset now) => mail switch
	{
		Mail.Confirm => new SendResult(subscriber, Sent: true, ConfirmSent: true, DueAt: now + ConfirmLimit),
		Mail.Post post => new SendResult(subscriber, PostId: post.Id, Sent: true),
		Mail.Series series => new SendResult(subscriber, EmailId: series.Email.Id, Sent: true),
		_ => throw new ArgumentOutOfRangeException(nameof(mail)),
	};

	private Task<DateTimeOffset?> NextDueAsync(CancellationToken ct) =>
		db.NewsletterSubscribers.MinAsync(s => s.DueAt, ct);

	/// <summary>The mails are out: gives up only on shutdown, else they would be sent again.</summary>
	private async Task SaveAsync(Batch batch, CancellationToken ct)
	{
		while (true)
		{
			try
			{
				await NewsletterSql.SaveAsync(db, batch.Results, batch.Rules, CancellationToken.None);
				return;
			}
			catch (Exception e) when (!ct.IsCancellationRequested)
			{
				logger.LogError(e, "Newsletter: saving what was sent failed, trying again.");
				await Task.Delay(TimeSpan.FromSeconds(5), CancellationToken.None);
			}
		}
	}

	/// <summary>
	/// Posts before the series; the same conditions as <see cref="NewsletterSql"/>'s due time. Null = nothing (any more).
	/// </summary>
	private static Mail? Next(NewsletterSubscriber s, Batch batch)
	{
		if (s.ConfirmedAt is null)
			return new Mail.Confirm();
		var rules = batch.Rules;
		foreach (var id in s.PendingPosts)
			if (batch.Posts.TryGetValue(id, out var post) && post.PublishedAt + rules.PostDelay <= rules.Now)
				return post;
		return rules.Series.Length > 0 && (s.LastSeriesAt is null || s.LastSeriesAt + rules.Interval <= rules.Now)
			&& batch.Content.NextFor(s) is { } email
				? new Mail.Series(email)
				: null;
	}

	/// <summary>
	/// Tried again later, given up after three days. A server refusing everybody (relaying denied) looks the same, so
	/// only if somebody else got a mail since.
	/// </summary>
	private async Task<SendResult> RejectAsync(NewsletterSubscriber s, Batch batch, string reason, CancellationToken ct)
	{
		var since = s.RejectedSince ?? batch.Now;
		var givenUp = batch.Now - since >= RejectedLimit
			&& (batch.LastSentAt ??= await db.NewsletterSubscribers.MaxAsync(other => other.LastSentAt, ct)) > since;
		logger.LogWarning("Newsletter: subscriber {Id} refused{GivenUp}: {Reason}", s.Id, givenUp ? ", given up" : "", reason);
		if (givenUp && s.ConfirmedAt is null)
			batch.Expired.Add(s.Id);
		return new SendResult(s.Id, GivenUp: givenUp, RejectedSince: since, DueAt: givenUp ? null : batch.Now + RejectedRetry);
	}

	private async Task<EmailMessage?> ComposeAsync(Mail mail, NewsletterSubscriber s, CancellationToken ct)
	{
		// a language taken out of the config since
		var lang = cms.Site.Lang.Resolve(s.Lang);
		if (!_rendered.TryGetValue((mail, lang), out var rendered))
		{
			try
			{
				rendered = await RenderAsync(mail, lang, ct);
			}
			// this mail's fault (e.g. the site's design throws on it), like a page that can't be rendered
			catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.InternalServerError)
			{
				logger.LogError("Newsletter: {Mail} ({Lang}) can't be rendered, tried again in {Delay}: {Message}",
					mail.Name, lang, UnrenderableRetry, e.Message);
			}
			_rendered[(mail, lang)] = rendered;
		}
		return rendered is null ? null : Personal(rendered, s.Email, s.Token, unsubscribe: mail is not Mail.Confirm);
	}

	private async Task<RenderedEmail> RenderAsync(Mail mail, string lang, CancellationToken ct)
	{
		var config = await publicCache.SiteConfigAsync(siteConfig, lang, ct);
		var site = BaseUrl + (lang == cms.Site.Lang.DefaultCode ? "" : $"/{lang}");
		var unsubscribe = $"{site}/newsletter-unsubscribe?token={TokenPlaceholder}";
		return await renderer.RenderEmailAsync(mail switch
		{
			Mail.Confirm => new EmailState("confirm", lang, BaseUrl, config,
				ActionUrl: $"{site}/newsletter-confirm?token={TokenPlaceholder}"),
			Mail.Post post => new EmailState("post", lang, BaseUrl, config, Post: await SummaryAsync(post, lang, ct),
				ActionUrl: post.ExternalUrl ?? $"{site}/{post.Slug}", UnsubscribeUrl: unsubscribe),
			Mail.Series { Email: var email } => new EmailState("series", lang, BaseUrl, config, email.Subject, email.Body,
				UnsubscribeUrl: unsubscribe),
			_ => throw new ArgumentOutOfRangeException(nameof(mail)),
		}, ct);
	}

	private async Task<PublicPostSummary> SummaryAsync(Mail.Post post, string lang, CancellationToken ct) =>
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
		var rendered = await RenderAsync(new Mail.Series(email), cms.Site.Lang.DefaultCode, ct);
		await sender.SendAsync(Personal(rendered with { Subject = $"[Test] {rendered.Subject}" }, to, "test", unsubscribe: true), ct);
	}
}
