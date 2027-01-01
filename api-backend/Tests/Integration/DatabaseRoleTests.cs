using api_backend.Services;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace api_backend.Tests.Integration;

/// <summary>The setup of the app's database role. That the app works with it is what every other test shows.</summary>
public class DatabaseRoleTests : IAsyncLifetime
{
	private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:19-alpine").Build();
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private string Admin => _postgres.GetConnectionString();
	private string App(string password = "first") =>
		new NpgsqlConnectionStringBuilder(Admin) { Username = "cms_app", Password = password }.ConnectionString;

	public async ValueTask InitializeAsync() => await _postgres.StartAsync();
	public async ValueTask DisposeAsync()
	{
		GC.SuppressFinalize(this);
		await _postgres.DisposeAsync();
	}

	[Fact]
	public async Task ExistingInstall_IsHandedOver_AndKeepsMigrating()
	{
		// as older versions left it: everything belongs to the superuser
		await MigrateAsync(Admin);
		await ExecuteAsync(Admin, """
			CREATE TYPE site_enum AS ENUM ('a');
			CREATE SEQUENCE site_numbers;
			CREATE TABLE "Site Table" (id serial PRIMARY KEY, kind site_enum);
			CREATE VIEW site_view AS SELECT * FROM "Site Table";
			CREATE FUNCTION site_function(int) RETURNS int LANGUAGE sql AS 'SELECT $1';
			CREATE EXTENSION pg_trgm;
			""");

		(await IsSuperuserAsync(Admin)).Should().BeTrue();
		await DatabaseRole.EnsureAsync(Admin, App(), Ct);
		await DatabaseRole.EnsureAsync(Admin, App(), Ct); // every start

		(await IsSuperuserAsync(App())).Should().BeFalse();
		await MigrateAsync(App());
		await ExecuteAsync(App(), """
			ALTER TABLE staff ADD COLUMN later int;
			INSERT INTO "Site Table" (kind) VALUES ('a');
			ALTER TYPE site_enum ADD VALUE 'b';
			DROP VIEW site_view;
			DROP FUNCTION site_function(int);
			DROP SEQUENCE site_numbers;
			""");
		// what a restore does first
		await ExecuteAsync(App(), "DROP SCHEMA public CASCADE; CREATE SCHEMA public;");
	}

	[Fact]
	public async Task NewPassword_ReplacesTheOld_AndExtraPrivilegesGo()
	{
		await DatabaseRole.EnsureAsync(Admin, App(), Ct);
		await ExecuteAsync(Admin, "ALTER ROLE cms_app SUPERUSER CREATEROLE");

		await DatabaseRole.EnsureAsync(Admin, App("sec'ond"), Ct);

		(await IsSuperuserAsync(App("sec'ond"))).Should().BeFalse();
		NpgsqlConnection.ClearAllPools();
		var old = () => ExecuteAsync(App(), "SELECT 1");
		(await old.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InvalidPassword);
	}

	[Fact]
	public async Task SameUserForBoth_IsRefused()
	{
		var same = () => DatabaseRole.EnsureAsync(Admin, Admin, Ct);
		await same.Should().ThrowAsync<InvalidOperationException>().WithMessage("*must differ*");
	}

	private static async Task MigrateAsync(string connection)
	{
		await using var db = Db(connection);
		await db.Database.MigrateAsync(Ct);
	}

	private static async Task<bool> IsSuperuserAsync(string connection)
	{
		await using var db = Db(connection);
		return await DatabaseRole.IsSuperuserAsync(db, Ct);
	}

	private static AppDbContext Db(string connection) =>
		new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options);

	private static async Task ExecuteAsync(string connection, string sql)
	{
		await using var conn = new NpgsqlConnection(connection);
		await conn.OpenAsync(Ct);
		await using var cmd = new NpgsqlCommand(sql, conn);
		await cmd.ExecuteNonQueryAsync(Ct);
	}
}
