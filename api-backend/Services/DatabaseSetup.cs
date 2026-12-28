using api_backend.Services.Auth;
using api_backend.Services.Menus;
using api_backend.Services.Pages;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services;

/// <summary>
/// Everything the app relies on in its database: current schema, a super admin, the config's pages, the main menu. Runs
/// at every start and after a restore (a backup may be older than the schema and the config). Repeatable.
/// </summary>
public static class DatabaseSetup
{
	public static async Task RunAsync(IServiceProvider services, CancellationToken ct = default)
	{
		using (var scope = services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
			await db.Database.MigrateAsync(ct);
			await PostExcerpts.FillMissingAsync(db, ct);
		}
		await StaffBootstrapper.EnsureSuperAdminAsync(services, ct);
		await PageSeeder.EnsureAsync(services, ct);
		await MenuService.EnsureMainAsync(services, ct);
	}
}
