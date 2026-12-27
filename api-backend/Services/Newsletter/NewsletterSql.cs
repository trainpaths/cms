using api_backend.Models.Newsletter;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace api_backend.Services.Newsletter;

/// <summary>What happened to one due subscriber in a batch.</summary>
/// <param name="EmailId">series email they got</param>
/// <param name="PostId">post they were told about</param>
/// <param name="DueAt">only for unconfirmed (expiry) and rejected (next try) ones, the others' is worked out</param>
public sealed record SendResult(Guid Id, Guid? EmailId = null, Guid? PostId = null, bool Sent = false,
	bool ConfirmSent = false, bool GivenUp = false, DateTimeOffset? RejectedSince = null, DateTimeOffset? DueAt = null);

/// <summary>
/// The set-based writes: one statement however many subscribers there are. When somebody's next mail is due is worked out
/// in one place only, <see cref="DueAt"/>.
/// </summary>
public static class NewsletterSql
{
	/// <summary>
	/// The earlier of: the first pending post that is published + the delay; the next series email (at once for a new
	/// subscriber, who keeps their place in the queue; else the interval after the last one). LEAST ignores nulls: nothing
	/// to come = null.
	/// </summary>
	private const string DueAt = """
		LEAST(
			CASE WHEN @posts AND cardinality(s."PendingPosts") > 0 THEN
				(SELECT min(p."PublishedAt") + make_interval(secs => @delay) FROM pages p
				WHERE p."Id" = ANY (s."PendingPosts") AND p."Status" = 'Published') END,
			CASE WHEN NOT (@series <@ s."Received") THEN
				COALESCE(s."LastSeriesAt" + make_interval(secs => @interval), LEAST(s."DueAt", @now)) END)
		""";

	private const string Reachable = """s."ConfirmedAt" IS NOT NULL AND s."RejectedSince" IS NULL""";

	// only rows that differ: writing 20 000 unchanged ones takes half a second and 16 MB of WAL, comparing them 10 ms
	private const string RescheduleAll = $"""
		UPDATE newsletter_subscribers s SET "DueAt" = {DueAt} WHERE {Reachable} AND s."DueAt" IS DISTINCT FROM {DueAt}
		""";

	// two statements, one round trip, one implicit transaction. No '{}' in raw SQL: EF takes braces as placeholders
	private const string Save = $"""
		UPDATE newsletter_subscribers s SET
			"Received" = CASE WHEN v.email IS NULL THEN s."Received" ELSE array_append(s."Received", v.email) END,
			"PendingPosts" = CASE WHEN v.given_up THEN ARRAY[]::uuid[] ELSE array_remove(s."PendingPosts", v.post) END,
			"LastSeriesAt" = CASE WHEN v.email IS NULL THEN s."LastSeriesAt" ELSE @now END,
			"LastSentAt" = CASE WHEN v.sent THEN @now ELSE s."LastSentAt" END,
			"ConfirmSentAt" = CASE WHEN v.confirm_sent THEN @now ELSE s."ConfirmSentAt" END,
			"RejectedSince" = v.rejected,
			"DueAt" = v.due
		FROM unnest(@ids, @emails, @postIds, @sent, @confirmSent, @givenUp, @rejected, @due)
			AS v(id, email, post, sent, confirm_sent, given_up, rejected, due)
		WHERE s."Id" = v.id;
		UPDATE newsletter_subscribers s SET "DueAt" = {DueAt} WHERE s."Id" = ANY (@ids) AND {Reachable}
		""";

	/// <summary>What <see cref="DueAt"/> depends on besides the row.</summary>
	/// <param name="Series">ids of all series emails; empty = none or switched off</param>
	/// <param name="Posts">announce posts</param>
	public sealed record Rules(DateTimeOffset Now, Guid[] Series, bool Posts, TimeSpan Interval, TimeSpan PostDelay)
	{
		internal object[] Parameters() =>
		[
			Param("now", NpgsqlDbType.TimestampTz, Now),
			Param("series", NpgsqlDbType.Array | NpgsqlDbType.Uuid, Series),
			Param("posts", NpgsqlDbType.Boolean, Posts),
			Param("interval", NpgsqlDbType.Double, Interval.TotalSeconds),
			Param("delay", NpgsqlDbType.Double, PostDelay.TotalSeconds),
		];
	}

	/// <summary>Everybody's <c>DueAt</c>, after a change of the emails, the settings or a post's status.</summary>
	public static Task RescheduleAsync(AppDbContext db, Rules rules, CancellationToken ct) =>
		db.Database.ExecuteSqlRawAsync(RescheduleAll, rules.Parameters(), ct);

	/// <summary>A batch's results + the next <c>DueAt</c> of its subscribers.</summary>
	public static Task SaveAsync(AppDbContext db, IReadOnlyList<SendResult> results, Rules rules, CancellationToken ct) =>
		db.Database.ExecuteSqlRawAsync(Save,
		[
			.. rules.Parameters(),
			Param("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, results.Select(r => r.Id).ToArray()),
			Param("emails", NpgsqlDbType.Array | NpgsqlDbType.Uuid, results.Select(r => r.EmailId).ToArray()),
			Param("postIds", NpgsqlDbType.Array | NpgsqlDbType.Uuid, results.Select(r => r.PostId).ToArray()),
			Param("sent", NpgsqlDbType.Array | NpgsqlDbType.Boolean, results.Select(r => r.Sent).ToArray()),
			Param("confirmSent", NpgsqlDbType.Array | NpgsqlDbType.Boolean, results.Select(r => r.ConfirmSent).ToArray()),
			Param("givenUp", NpgsqlDbType.Array | NpgsqlDbType.Boolean, results.Select(r => r.GivenUp).ToArray()),
			Param("rejected", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz, results.Select(r => r.RejectedSince).ToArray()),
			Param("due", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz, results.Select(r => r.DueAt).ToArray()),
		], ct);

	/// <summary>
	/// Queues a new post for everybody but the given-up addresses, unless the owner switched post emails off. In the
	/// publish's transaction; <c>DueAt</c> follows with <see cref="NewsletterSignal.Changed"/>.
	/// </summary>
	public static Task AnnouncePostAsync(AppDbContext db, Guid postId, CancellationToken ct) =>
		db.Database.ExecuteSqlAsync($"""
			UPDATE newsletter_subscribers SET "PendingPosts" = array_append("PendingPosts", {postId})
			WHERE "ConfirmedAt" IS NOT NULL AND ("RejectedSince" IS NULL OR "DueAt" IS NOT NULL)
			AND COALESCE((SELECT "PostEmails" FROM newsletter_settings), true)
			""", ct);

	/// <summary>
	/// A signup, known address or not (so neither the answer nor its timing tells). Known: a refused address gets another
	/// chance, an unconfirmed one a new confirm email, at most once a day.
	/// </summary>
	/// <param name="confirmed">false = the address has to be confirmed first</param>
	public static Task SignUpAsync(AppDbContext db, string email, string token, string lang, bool confirmed,
		DateTimeOffset now, CancellationToken ct)
	{
		DateTimeOffset? confirmedAt = confirmed ? now : null;
		var dayAgo = now.AddDays(-1);
		return db.Database.ExecuteSqlAsync($"""
			INSERT INTO newsletter_subscribers AS s ("Id", "Email", "Token", "Lang", "CreatedAt", "ConfirmedAt", "DueAt")
			VALUES ({Guid.NewGuid()}, {email}, {token}, {lang}, {now}, {confirmedAt}, {now})
			ON CONFLICT ("Email") DO UPDATE SET
				"ConfirmedAt" = COALESCE(s."ConfirmedAt", excluded."ConfirmedAt"),
				"ConfirmSentAt" = CASE WHEN s."ConfirmedAt" IS NULL AND s."ConfirmSentAt" < {dayAgo}
					THEN NULL ELSE s."ConfirmSentAt" END,
				"RejectedSince" = NULL,
				"DueAt" = CASE WHEN s."RejectedSince" IS NOT NULL
					OR (s."ConfirmedAt" IS NULL AND (excluded."ConfirmedAt" IS NOT NULL OR s."ConfirmSentAt" < {dayAgo}))
					THEN excluded."DueAt" ELSE s."DueAt" END
			""", ct);
	}

	/// <summary>False = unknown token. Opening the link twice is fine.</summary>
	public static async Task<bool> ConfirmAsync(AppDbContext db, string token, DateTimeOffset now, CancellationToken ct) =>
		await db.Database.ExecuteSqlAsync($"""
			UPDATE newsletter_subscribers SET "ConfirmedAt" = COALESCE("ConfirmedAt", {now}),
				"DueAt" = CASE WHEN "ConfirmedAt" IS NULL THEN {now} ELSE "DueAt" END
			WHERE "Token" = {token}
			""", ct) > 0;

	public static Task ReorderAsync(AppDbContext db, Guid[] ids, CancellationToken ct) =>
		db.Database.ExecuteSqlAsync($"""
			UPDATE newsletter_emails e SET "Position" = v.position
			FROM unnest({ids}) WITH ORDINALITY AS v(id, position) WHERE e."Id" = v.id
			""", ct);

	/// <summary>Posts still waiting are dropped with post emails off: switching them on again announces no old ones.</summary>
	public static Task SaveSettingsAsync(AppDbContext db, NewsletterSettings settings, CancellationToken ct) =>
		db.Database.ExecuteSqlAsync($"""
			INSERT INTO newsletter_settings ("Id", "IntervalDays", "PostEmails")
			VALUES ({NewsletterSettings.SingletonId}, {settings.IntervalDays}, {settings.PostEmails})
			ON CONFLICT ("Id") DO UPDATE SET "IntervalDays" = excluded."IntervalDays", "PostEmails" = excluded."PostEmails";
			UPDATE newsletter_subscribers SET "PendingPosts" = DEFAULT
			WHERE NOT {settings.PostEmails} AND cardinality("PendingPosts") > 0
			""", ct);

	private static NpgsqlParameter Param(string name, NpgsqlDbType type, object value) => new(name, type) { Value = value };
}
