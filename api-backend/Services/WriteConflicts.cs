using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_backend.Services;

/// <summary>Writes that lost against another request at the same moment.</summary>
public static class WriteConflicts
{
	/// <summary>Another row has the value of a unique column already.</summary>
	public static bool IsUniqueViolation(this DbUpdateException e) =>
		e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
