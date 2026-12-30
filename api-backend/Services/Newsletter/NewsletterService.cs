using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using api_backend.Models.Dto;
using api_backend.Models.Newsletter;
using api_backend.Services.Auth;
using api_backend.Services.Cms;
using api_backend.Services.Email;
using api_backend.Services.Pages;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Newsletter;

/// <summary>Signup, confirm, unsubscribe and the admin tab. Sending: <see cref="NewsletterMailer"/>.</summary>
public sealed partial class NewsletterService(
	AppDbContext db,
	CmsConfig cms,
	NewsletterCache cache,
	NewsletterSignal signal,
	NewsletterMailer mailer,
	IEmailSender sender)
{
	public const int PageSize = 50;

	/// <summary>
	/// One plain address. Leaves out address-list syntax (<c>a&lt;victim@x.ch&gt;</c> or <c>victim@x.ch,1</c> would each
	/// count as a new subscriber while the mail goes to the victim), quotes and control characters.
	/// </summary>
	[GeneratedRegex(@"^[a-z0-9_!#$%&'*+/=?^`{|}~-]+(\.[a-z0-9_!#$%&'*+/=?^`{|}~-]+)*@([\p{L}\p{M}\p{N}-]+\.)+[\p{L}\p{M}\p{N}-]+\z")]
	private static partial Regex AddressPattern();

	public static bool IsAddress(string email) =>
		email.Length <= NewsletterLimits.MaxEmailLength && AddressPattern().IsMatch(email);

	// ── public ──────────────────────────────────────────────────────────────

	public async Task<ServiceResult<NewsletterSignupResult>> SignUpAsync(NewsletterSignupRequest req, CancellationToken ct)
	{
		var result = ServiceResult.Ok(new NewsletterSignupResult(cms.Newsletter.ConfirmSignup));
		if (!string.IsNullOrWhiteSpace(req.Website))
			return result;
		var email = req.Email.Trim().ToLowerInvariant();
		if (!IsAddress(email))
			return ServiceResult.Invalid("Not an email address.");
		await NewsletterSql.SignUpAsync(db, email, SecureToken.Create().RawToken, cms.Site.Lang.Resolve(req.Lang),
			!cms.Newsletter.ConfirmSignup, DateTimeOffset.UtcNow, ct);
		signal.Wake();
		return result;
	}

	public async Task<NewsletterTokenResult> ConfirmAsync(string token, CancellationToken ct)
	{
		var found = await NewsletterSql.ConfirmAsync(db, token, DateTimeOffset.UtcNow, ct);
		if (found) signal.Wake();
		return new NewsletterTokenResult(found);
	}

	public async Task<NewsletterTokenResult> UnsubscribeAsync(string token, CancellationToken ct) =>
		new(await db.NewsletterSubscribers.Where(s => s.Token == token).ExecuteDeleteAsync(ct) > 0);

	// ── admin ───────────────────────────────────────────────────────────────

	public async Task<NewsletterOverview> OverviewAsync(CancellationToken ct)
	{
		var content = await cache.GetAsync(db, ct);
		return new NewsletterOverview(content.Emails.Select(ToItem).ToList(),
			new NewsletterSettingsDto(content.Settings.IntervalDays, content.Settings.PostEmails),
			await db.NewsletterSubscribers.CountAsync(ct), cms.Newsletter.Series, cms.Newsletter.PostEmails, sender.Delivers);
	}

	private static NewsletterEmailItem ToItem(NewsletterEmail e) => new(e.Id, e.Subject, e.Body!, e.UpdatedAt);

	/// <param name="id">null = a new email at the end</param>
	public async Task<ServiceResult<NewsletterEmailItem>> SaveEmailAsync(Guid? id, SaveNewsletterEmailRequest req,
		CancellationToken ct)
	{
		ServiceResult<NewsletterEmailItem> Invalid(string detail) =>
			ServiceResult.Invalid(detail);

		var subject = req.Subject.Trim();
		if (subject.Length is 0 or > NewsletterLimits.MaxSubjectLength || subject.Any(char.IsControl))
			return Invalid($"The subject must be 1-{NewsletterLimits.MaxSubjectLength} characters.");
		var (body, error) = RichText.Normalize(req.Body);
		if (error is not null || body is null)
			return Invalid(error ?? "The email has no text.");

		var emails = (await cache.GetAsync(db, ct)).Emails;
		if (id is null && emails.Count >= NewsletterLimits.MaxEmails)
			return Invalid($"At most {NewsletterLimits.MaxEmails} emails.");
		var email = new NewsletterEmail
		{
			Id = id ?? Guid.NewGuid(),
			Subject = subject,
			Body = body,
			Position = id is null
				? (emails.Count == 0 ? 0 : emails.Max(e => e.Position)) + 1
				: emails.FirstOrDefault(e => e.Id == id)?.Position ?? 0,
		};
		if (id is null)
			db.NewsletterEmails.Add(email);
		else if (emails.All(e => e.Id != id))
			return ServiceResult.NotFound;
		else
		{
			// the whole row is known: no read first
			db.NewsletterEmails.Attach(email);
			db.Entry(email).Property(e => e.Subject).IsModified = true;
			db.Entry(email).Property(e => e.Body).IsModified = true;
			db.Entry(email).Property(e => e.UpdatedAt).IsModified = true;
		}
		try
		{
			await db.SaveChangesAsync(ct);
		}
		catch (DbUpdateConcurrencyException)
		{
			return ServiceResult.NotFound;
		}
		signal.Changed();
		return ServiceResult.Ok(ToItem(email));
	}

	public async Task<ServiceResult<bool>> DeleteEmailAsync(Guid id, CancellationToken ct)
	{
		if (await db.NewsletterEmails.Where(e => e.Id == id).ExecuteDeleteAsync(ct) == 0)
			return ServiceResult.NotFound;
		signal.Changed();
		return ServiceResult.Ok(true);
	}

	public async Task<ServiceResult<bool>> ReorderAsync(List<Guid> ids, CancellationToken ct)
	{
		var emails = (await cache.GetAsync(db, ct)).Emails;
		if (ids.Count != emails.Count || !emails.Select(e => e.Id).ToHashSet().SetEquals(ids))
			return ServiceResult.Conflict("The emails changed meanwhile. Reload the page.");
		await NewsletterSql.ReorderAsync(db, [.. ids], ct);
		signal.Changed();
		return ServiceResult.Ok(true);
	}

	public async Task<ServiceResult<NewsletterTestResult>> SendTestAsync(Guid id, string to, CancellationToken ct)
	{
		if ((await cache.GetAsync(db, ct)).Emails.FirstOrDefault(e => e.Id == id) is not { } email)
			return ServiceResult.NotFound;
		if (!sender.Delivers)
			return ServiceResult.Conflict("SMTP is not set up (SMTP_HOST in .env).");
		try
		{
			await mailer.SendTestAsync(email, to, ct);
		}
		catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
		{
			return ServiceResult.Conflict(e.Message);
		}
		return ServiceResult.Ok(new NewsletterTestResult(to));
	}

	public async Task<ServiceResult<NewsletterSettingsDto>> SaveSettingsAsync(NewsletterSettingsDto req, CancellationToken ct)
	{
		if (req.IntervalDays is not (>= 0 and <= NewsletterLimits.MaxIntervalDays))
			return ServiceResult.Invalid($"The interval must be 0-{NewsletterLimits.MaxIntervalDays} days.");
		await NewsletterSql.SaveSettingsAsync(db,
			new NewsletterSettings { IntervalDays = req.IntervalDays, PostEmails = req.PostEmails }, ct);
		signal.Changed();
		return ServiceResult.Ok(req);
	}

	/// <summary>Newest first, <see cref="PageSize"/> per page (from 1), optionally only addresses containing a text.</summary>
	public async Task<NewsletterSubscriberPage> SubscribersAsync(string? search, int page, CancellationToken ct)
	{
		var query = db.NewsletterSubscribers.AsNoTracking();
		if (search?.Trim().ToLowerInvariant() is { Length: > 0 } text)
			query = query.Where(s => s.Email.Contains(text));
		var total = await query.CountAsync(ct);
		var rows = total == 0
			? []
			: await query.OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id)
				.Skip((Math.Clamp(page, 1, 1_000_000) - 1) * PageSize).Take(PageSize).ToListAsync(ct);
		var content = await cache.GetAsync(db, ct);
		return new NewsletterSubscriberPage(rows.Select(s => new NewsletterSubscriberItem(s.Id, s.Email, s.Lang, s.CreatedAt,
			s.ConfirmedAt is not null, s.LastSentAt, content.NextFor(s)?.Id,
			s.RejectedSince is not null, s.DueAt)).ToList(), total);
	}

	/// <summary>
	/// Every subscriber as CSV, newest first: <c>email,language,signed_up,status</c> (<c>active</c>, <c>unconfirmed</c> or
	/// <c>refused</c>). No value needs quotes: <see cref="AddressPattern"/> allows neither commas nor quotes.
	/// </summary>
	public async Task<byte[]> ExportSubscribersAsync(CancellationToken ct)
	{
		var rows = await db.NewsletterSubscribers.AsNoTracking()
			.OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id)
			.Select(s => new { s.Email, s.Lang, s.CreatedAt, Confirmed = s.ConfirmedAt != null, Refused = s.RejectedSince != null })
			.ToListAsync(ct);
		// BOM: Excel misreads umlaut domains without
		var csv = new StringBuilder("\uFEFFemail,language,signed_up,status\r\n");
		foreach (var s in rows)
		{
			// anyone can sign up "=…@x.ch": spreadsheets would run it as formula
			if (s.Email[0] is '=' or '+' or '-')
				csv.Append('\'');
			var status = !s.Confirmed ? "unconfirmed" : s.Refused ? "refused" : "active";
			csv.Append(CultureInfo.InvariantCulture, $"{s.Email},{s.Lang},{s.CreatedAt.UtcDateTime:yyyy-MM-dd},{status}\r\n");
		}
		return Encoding.UTF8.GetBytes(csv.ToString());
	}

	public async Task<ServiceResult<bool>> DeleteSubscriberAsync(Guid id, CancellationToken ct) =>
		await db.NewsletterSubscribers.Where(s => s.Id == id).ExecuteDeleteAsync(ct) > 0
			? ServiceResult.Ok(true)
			: ServiceResult.NotFound;
}
