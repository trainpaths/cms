using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_backend.Services;

/// <summary>Writes that lost against another request at the same moment.</summary>
public static class WriteConflicts
{
	private const int Attempts = 5;

	/// <summary>Another row has the value of a unique column already.</summary>
	public static bool IsUniqueViolation(this DbUpdateException e) =>
		e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

	/// <summary>
	/// Runs <paramref name="write"/> again when what it looked up first was no longer true at the save: a slug taken or a tag
	/// created, deleted meanwhile. The new run sees the other request's data, so it picks another slug, uses that tag or
	/// reports the conflict. <paramref name="write"/> has to load everything itself: nothing stays tracked.
	/// </summary>
	public static async Task<T> RetryLostRaceAsync<T>(this DbContext db, Func<Task<T>> write)
	{
		for (var attempt = 1; ; attempt++)
		{
			try
			{
				return await write();
			}
			catch (DbUpdateException e) when (attempt < Attempts && LostRace(e))
			{
				db.ChangeTracker.Clear();
			}
		}
	}

	private static bool LostRace(DbUpdateException e) =>
		e is DbUpdateConcurrencyException || e.InnerException is PostgresException
		{
			SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation
				or PostgresErrorCodes.DeadlockDetected,
		};
}
