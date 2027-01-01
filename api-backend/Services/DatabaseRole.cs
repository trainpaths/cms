using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_backend.Services;

/// <summary>
/// The database role the app connects with: owns the <c>public</c> schema, is no superuser. Restoring a backup runs the
/// SQL in the archive, and as a superuser that SQL could start programs in the database container
/// (<c>COPY … FROM PROGRAM</c>). The one-shot <c>db-init</c> container runs <see cref="EnsureAsync"/> with the superuser
/// before the api starts, so the api never sees those credentials. Why: claude-context/ARCHITECTURE.md → Database roles.
/// </summary>
public static class DatabaseRole
{
	/// <summary>Command line switch of the api image: set the role up and exit.</summary>
	public const string SetupSwitch = "--setup-database-role";

	/// <summary>Connection string of the superuser; only the setup run gets it.</summary>
	public const string AdminConnectionName = "PostgresAdmin";

	/// <summary>
	/// What an older install created as the superuser, each as the ALTER that hands it over. Not REASSIGN OWNED: Postgres
	/// refuses it for the superuser made by initdb. Left out: objects of extensions, and sequences of columns and row
	/// types of tables, which follow their table.
	/// </summary>
	private const string ForeignObjects = """
		SELECT format(
			CASE c.relkind WHEN 'v' THEN 'ALTER VIEW %s OWNER TO %I' WHEN 'm' THEN 'ALTER MATERIALIZED VIEW %s OWNER TO %I'
				WHEN 'S' THEN 'ALTER SEQUENCE %s OWNER TO %I' WHEN 'f' THEN 'ALTER FOREIGN TABLE %s OWNER TO %I'
				ELSE 'ALTER TABLE %s OWNER TO %I' END, c.oid::regclass, $1)
		FROM pg_class c
		WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f')
			AND pg_get_userbyid(c.relowner) <> $1
			AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid = 'pg_class'::regclass AND d.objid = c.oid
				AND (d.deptype = 'e' OR c.relkind = 'S' AND d.deptype IN ('a', 'i')))
		UNION ALL
		SELECT format('ALTER ROUTINE %s OWNER TO %I', p.oid::regprocedure, $1)
		FROM pg_proc p
		WHERE p.pronamespace = 'public'::regnamespace AND pg_get_userbyid(p.proowner) <> $1
			AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid = 'pg_proc'::regclass AND d.objid = p.oid AND d.deptype = 'e')
		UNION ALL
		SELECT format('ALTER TYPE %s OWNER TO %I', t.oid::regtype, $1)
		FROM pg_type t LEFT JOIN pg_class c ON c.oid = t.typrelid
		WHERE t.typnamespace = 'public'::regnamespace AND pg_get_userbyid(t.typowner) <> $1
			AND (t.typtype IN ('e', 'd', 'r') OR t.typtype = 'c' AND c.relkind = 'c')
			AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.classid = 'pg_type'::regclass AND d.objid = t.oid AND d.deptype = 'e')
		""";

	/// <summary>
	/// Creates the role of <paramref name="appConnection"/> (or sets its password and takes its privileges away) and hands
	/// it everything in <c>public</c>. Repeatable, all or nothing.
	/// </summary>
	public static async Task EnsureAsync(string adminConnection, string appConnection, CancellationToken ct = default)
	{
		var app = new NpgsqlConnectionStringBuilder(appConnection);
		if (string.IsNullOrEmpty(app.Username) || string.IsNullOrEmpty(app.Password))
			throw new InvalidOperationException("The app's database user and password must be set (DB_APP_USER, DB_APP_PASSWORD).");
		if (app.Username == new NpgsqlConnectionStringBuilder(adminConnection).Username)
			throw new InvalidOperationException("The app needs its own database user: DB_APP_USER must differ from DB_USER.");

		await using var source = NpgsqlDataSource.Create(adminConnection);
		await using var conn = await source.OpenConnectionAsync(ct);
		await using var tx = await conn.BeginTransactionAsync(ct);

		// superuser in a database whose content may come from a restored backup: nothing in `public` may stand in for a
		// system function or operator
		await ExecuteAsync(conn, "SET LOCAL search_path = pg_catalog, pg_temp", ct);

		var exists = (await TextsAsync(conn, "SELECT rolname::text FROM pg_roles WHERE rolname = $1", ct, app.Username)).Count > 0;
		await ExecuteFormattedAsync(conn,
			$"SELECT format('{(exists ? "ALTER" : "CREATE")} ROLE %I WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD %L', $1, $2)",
			ct, app.Username, app.Password);
		// CREATE: a restore drops and creates the schema
		await ExecuteFormattedAsync(conn,
			"SELECT format('GRANT CONNECT, CREATE, TEMPORARY ON DATABASE %I TO %I', current_database(), $1)", ct, app.Username);
		await ExecuteFormattedAsync(conn, "SELECT format('ALTER SCHEMA public OWNER TO %I', $1)", ct, app.Username);
		await ExecuteFormattedAsync(conn, ForeignObjects, ct, app.Username);

		await tx.CommitAsync(ct);
	}

	public static Task<bool> IsSuperuserAsync(AppDbContext db, CancellationToken ct = default) =>
		db.Database.SqlQuery<bool>($"""SELECT rolsuper AS "Value" FROM pg_catalog.pg_roles WHERE rolname = current_user""")
			.SingleAsync(ct);

	// DDL takes no parameters: Postgres quotes the names and the password itself (format), then the result runs
	private static async Task ExecuteFormattedAsync(NpgsqlConnection conn, string sql, CancellationToken ct, params string[] args)
	{
		foreach (var statement in await TextsAsync(conn, sql, ct, args))
			await ExecuteAsync(conn, statement, ct);
	}

	private static async Task<List<string>> TextsAsync(NpgsqlConnection conn, string sql, CancellationToken ct, params string[] args)
	{
		await using var cmd = new NpgsqlCommand(sql, conn);
		foreach (var arg in args)
			cmd.Parameters.Add(new NpgsqlParameter<string> { TypedValue = arg });
		await using var reader = await cmd.ExecuteReaderAsync(ct);
		var texts = new List<string>();
		while (await reader.ReadAsync(ct))
			texts.Add(reader.GetString(0));
		return texts;
	}

	private static async Task ExecuteAsync(NpgsqlConnection conn, string sql, CancellationToken ct)
	{
		await using var cmd = new NpgsqlCommand(sql, conn);
		await cmd.ExecuteNonQueryAsync(ct);
	}
}
