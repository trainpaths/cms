using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using api_backend.Models.Auth.JWT;
using api_backend.Models.Backup;
using api_backend.Models.Dto;
using api_backend.Models.Media;
using api_backend.Models.Newsletter;
using api_backend.Services.Backup;
using api_backend.Services.Media;
using api_backend.Services.Pages;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace api_backend.Tests.Integration;

/// <summary>
/// Real backups and restores (pg_dump / pg_restore / psql against the test container). Skipped without
/// postgresql-client-19 on the PATH; CI installs it. Own class = own database: a restore replaces everything.
/// </summary>
public class BackupRoundTripTests : IClassFixture<ApiFactory>
{
	private const string Base = "/api/backups";
	private readonly ApiFactory _factory;
	private readonly HttpClient _client;
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public BackupRoundTripTests(ApiFactory factory)
	{
		_factory = factory;
		_client = factory.CreateCookielessClient();
	}

	[Fact]
	public async Task BackupThenRestore_BringsBackDataAndMedia_KeepsSchedule_EndsSessions()
	{
		Assert.SkipUnless(BackupTestHelpers.PgToolsAvailable, "pg_dump not installed (postgresql-client-19)");
		var admin = await BackupTestHelpers.CreateStaffTokenAsync(_factory, superAdmin: true);

		// state A: a page with an image
		var image = await AddMediaAsync("a");
		var kept = await CreatePageAsync(admin, "Kept page", image.Id);
		await AddRefreshTokenAsync();
		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
			db.NewsletterSubscribers.Add(new NewsletterSubscriber { Email = "reader@test.com", Token = "t", Lang = "en" });
			await db.SaveChangesAsync(Ct);
		}

		var create = await Send(HttpMethod.Post, Base, admin);
		create.StatusCode.Should().Be(HttpStatusCode.Created);
		var backup = (await create.Content.ReadFromJsonAsync<BackupInfo>(Ct))!;
		backup.Kind.Should().Be(BackupKind.Manual);
		backup.MediaCount.Should().Be(1);

		// state B: page deleted, image row + blob gone, another page + image, a new schedule
		(await PagesApi(HttpMethod.Delete, $"/{kept}", admin)).StatusCode.Should().Be(HttpStatusCode.NoContent);
		await DeleteMediaAsync(image);
		using (var scope = _factory.Services.CreateScope())
			await scope.ServiceProvider.GetRequiredService<AppDbContext>().NewsletterSubscribers.ExecuteDeleteAsync(Ct);
		var later = await AddMediaAsync("b");
		await CreatePageAsync(admin, "Later page", later.Id);
		await Send(HttpMethod.Put, $"{Base}/settings", admin, new JsonObject
		{
			["interval"] = "daily",
			["timeOfDay"] = "02:15",
			["weekday"] = 0,
			["dayOfMonth"] = 1,
			["retention"] = 4,
		});

		var restore = await Send(HttpMethod.Post, $"{Base}/{backup.Name}/restore", admin);
		restore.StatusCode.Should().Be(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(Ct));
		var safety = (await restore.Content.ReadFromJsonAsync<RestoreResult>(Ct))!.PreRestoreBackup;
		safety.Should().StartWith("pre-restore-");

		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
			(await db.Pages.Select(p => p.Title).ToListAsync(Ct)).Should().Contain("Kept page").And.NotContain("Later page");
			(await db.MediaAssets.Select(m => m.StorageKey).ToListAsync(Ct)).Should().Equal(image.StorageKey);
			(await db.RefreshTokens.CountAsync(Ct)).Should().Be(0, "sessions are not part of a backup");
			(await db.NewsletterSubscribers.Select(s => s.Email).ToListAsync(Ct)).Should().Equal(["reader@test.com"],
				"the newsletter is the backup's too");
			var schedule = await db.BackupSettings.SingleAsync(Ct);
			schedule.Interval.Should().Be(BackupInterval.Daily);
			schedule.TimeOfDay.Should().Be(new TimeOnly(2, 15));
			schedule.Retention.Should().Be(4);
		}
		_factory.BlobStorage.Blobs.Should().ContainKey(image.StorageKey).And.NotContainKey(later.StorageKey);

		// undo with the pre-restore backup: state B again
		var admin2 = await BackupTestHelpers.CreateStaffTokenAsync(_factory, superAdmin: true);
		(await Send(HttpMethod.Post, $"{Base}/{safety}/restore", admin2)).StatusCode.Should().Be(HttpStatusCode.OK);
		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
			(await db.Pages.Select(p => p.Title).ToListAsync(Ct)).Should().Contain("Later page").And.NotContain("Kept page");
		}
		_factory.BlobStorage.Blobs.Should().ContainKey(later.StorageKey).And.NotContainKey(image.StorageKey);
	}

	[Fact]
	public async Task Restore_MakesVariantsAgain_AndRemovesThoseOfOtherMedia()
	{
		Assert.SkipUnless(BackupTestHelpers.PgToolsAvailable, "pg_dump not installed (postgresql-client-19)");
		var admin = await BackupTestHelpers.CreateStaffTokenAsync(_factory, superAdmin: true);
		var kept = await AddPhotoAsync();
		var backup = (await (await Send(HttpMethod.Post, Base, admin)).Content.ReadFromJsonAsync<BackupInfo>(Ct))!;
		(await ArchivedMediaAsync(backup.Name)).Should().Contain(kept.StorageKey)
			.And.NotContain(key => key.Contains('-'), "variants are made again after a restore");

		var later = await AddPhotoAsync();
		foreach (var key in VariantKeys(kept))
			_factory.BlobStorage.Blobs.TryRemove(key, out _); // as on another server
		(await Send(HttpMethod.Post, $"{Base}/{backup.Name}/restore", admin)).StatusCode.Should().Be(HttpStatusCode.OK);

		await WaitForVariantsAsync(kept.Id);
		_factory.BlobStorage.Blobs.Keys.Should().Contain(VariantKeys(kept))
			.And.NotContain(key => key.StartsWith(later.Id.ToString("N"), StringComparison.Ordinal));
		await DeleteMediaAsync(kept); // the other tests count media
	}

	[Fact]
	public async Task Restore_BackupFromAnOlderVersion_IsMigrated()
	{
		Assert.SkipUnless(BackupTestHelpers.PgToolsAvailable, "pg_dump not installed (postgresql-client-19)");
		var admin = await BackupTestHelpers.CreateStaffTokenAsync(_factory, superAdmin: true);
		var asset = await AddPhotoAsync();
		var post = await CreatePageAsync(admin, "Old post", asset.Id);

		// the database as an older CMS version left it: no variants, no newsletter, a post's text in its own column
		using (var scope = _factory.Services.CreateScope())
			await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync("""
				ALTER TABLE media_assets DROP COLUMN "Width", DROP COLUMN "Height", DROP COLUMN "VariantWidths", DROP COLUMN "VariantsVersion";
				ALTER TABLE staff DROP COLUMN "TotpSecret", DROP COLUMN "TotpPendingSecret", DROP COLUMN "TotpConfirmedAt", DROP COLUMN "TotpLastStep",
					DROP COLUMN "FailedCodes", DROP COLUMN "CodesLockedUntil", DROP COLUMN "FailedPasswords", DROP COLUMN "PasswordLockedUntil",
					DROP COLUMN "SessionsEndedAt";
				ALTER TABLE refresh_tokens DROP COLUMN "TwoFactorAt";
				DROP TABLE staff_recovery_codes;
				DROP TABLE newsletter_emails, newsletter_subscribers, newsletter_settings;
				ALTER TABLE pages ADD COLUMN "RichText" jsonb, ADD COLUMN "PublishedRichText" jsonb, DROP COLUMN "PublishedExcerpts",
					DROP COLUMN "ExternalUrl", DROP COLUMN "PublishedExternalUrl";
				UPDATE pages SET "RichText" = {0}::jsonb WHERE "Id" = {1};
				DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" >= '20261226162434_MediaVariants';
				""", ["""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"Old text"}]}]}""", post], Ct);
		foreach (var key in VariantKeys(asset))
			_factory.BlobStorage.Blobs.TryRemove(key, out _);

		// not over HTTP: this version can't sign anyone in on the old schema
		using (var scope = _factory.Services.CreateScope())
		{
			var backups = scope.ServiceProvider.GetRequiredService<BackupService>();
			var backup = (await backups.CreateAsync(BackupKind.Manual, Ct)).Value!;
			(await backups.RestoreAsync(backup.Name, Ct)).Error.Should().BeNull();
			(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Staff.AnyAsync(s => s.TotpConfirmedAt != null, Ct))
				.Should().BeFalse("a backup from before 2FA: everyone sets it up again");
		}

		var restored = await WaitForVariantsAsync(asset.Id);
		(restored.Width, restored.Height).Should().Be((700, 100));
		_factory.BlobStorage.Blobs.Keys.Should().Contain(VariantKeys(asset));
		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
			var blocks = (await db.Pages.AsNoTracking().SingleAsync(p => p.Id == post, Ct)).Blocks;
			PublicPageService.FirstParagraph([blocks[0]]).Should().Be("Old text");
			await db.Pages.Where(p => p.Id == post).ExecuteDeleteAsync(Ct);
		}
		await DeleteMediaAsync(asset);
	}

	[Fact]
	public async Task Download_ThenUpload_StoresAnIdenticalArchive()
	{
		Assert.SkipUnless(BackupTestHelpers.PgToolsAvailable, "pg_dump not installed (postgresql-client-19)");
		var admin = await BackupTestHelpers.CreateStaffTokenAsync(_factory, superAdmin: true);
		var backup = (await (await Send(HttpMethod.Post, Base, admin)).Content.ReadFromJsonAsync<BackupInfo>(Ct))!;

		var download = await Send(HttpMethod.Get, $"{Base}/{backup.Name}", admin);
		download.StatusCode.Should().Be(HttpStatusCode.OK);
		download.Content.Headers.ContentType!.MediaType.Should().Be("application/gzip");
		var bytes = await download.Content.ReadAsByteArrayAsync(Ct);
		bytes.Length.Should().Be((int)backup.Size);

		var upload = await BackupTestHelpers.UploadAsync(_client, admin, bytes, Ct);
		upload.StatusCode.Should().Be(HttpStatusCode.Created);
		var uploaded = (await upload.Content.ReadFromJsonAsync<BackupInfo>(Ct))!;
		uploaded.Kind.Should().Be(BackupKind.Upload);
		uploaded.CreatedAt.Should().Be(backup.CreatedAt);
		uploaded.Size.Should().Be(backup.Size);
	}

	/// <summary>
	/// A dump is a program: pg_restore prints its statements, psql runs them. Neither the database container (as the
	/// superuser) nor the api's (psql's <c>\!</c>) may execute what a crafted one asks for.
	/// </summary>
	[Theory]
	[InlineData("COPY pages FROM PROGRAM 'id';", "permission denied to COPY to or from an external program")]
	[InlineData("\n\\! touch {0}\n", "backslash commands are restricted")]
	public async Task Restore_CraftedDump_RunsNoPrograms_AndChangesNothing(string payload, string error)
	{
		Assert.SkipUnless(BackupTestHelpers.PgToolsAvailable, "pg_dump not installed (postgresql-client-19)");
		var admin = await BackupTestHelpers.CreateStaffTokenAsync(_factory, superAdmin: true);
		var marker = Path.Combine(_factory.BackupDirectory, "executed");
		payload = string.Format(payload, marker);

		// a comment reserves the room in the dump: same length, so its format stays intact
		var comment = new string('x', 300);
		byte[] dump;
		using (var scope = _factory.Services.CreateScope())
		{
			var database = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database;
#pragma warning disable EF1002 // constant text
			await database.ExecuteSqlRawAsync($"COMMENT ON TABLE tags IS '{comment}'", Ct);
			var backup = (await (await Send(HttpMethod.Post, Base, admin)).Content.ReadFromJsonAsync<BackupInfo>(Ct))!;
			await database.ExecuteSqlRawAsync("COMMENT ON TABLE tags IS NULL", Ct);
#pragma warning restore EF1002
			var file = Path.Combine(_factory.BackupDirectory, "crafted.dump");
			await BackupArchive.ScanAsync(Path.Combine(_factory.BackupDirectory, backup.Name), file, null, Ct);
			dump = await File.ReadAllBytesAsync(file, Ct);
			File.Delete(file);
		}
		var statement = System.Text.Encoding.UTF8.GetBytes($"COMMENT ON TABLE public.tags IS '{comment}';");
		var at = dump.AsSpan().IndexOf(statement);
		at.Should().BePositive("the dump holds the statement to replace");
		System.Text.Encoding.UTF8.GetBytes(payload.PadRight(statement.Length)).CopyTo(dump, at);

		string lastMigration;
		using (var scope = _factory.Services.CreateScope())
			lastMigration = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetMigrations().Last();
		var upload = await BackupTestHelpers.UploadAsync(_client, admin,
			BackupTestHelpers.Archive(BackupTestHelpers.Manifest(lastMigration), dump), Ct);
		var crafted = (await upload.Content.ReadFromJsonAsync<BackupInfo>(Ct))!;

		var restore = await Send(HttpMethod.Post, $"{Base}/{crafted.Name}/restore", admin);

		restore.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
		(await restore.Content.ReadAsStringAsync(Ct)).Should().Contain(error).And.Contain("nothing was changed");
		File.Exists(marker).Should().BeFalse();
		(await Send(HttpMethod.Get, Base, admin)).StatusCode.Should().Be(HttpStatusCode.OK, "the accounts are still there");
	}

	[Fact]
	public async Task ScheduledRun_CreatesAutoBackups_AndPrunesToRetention()
	{
		Assert.SkipUnless(BackupTestHelpers.PgToolsAvailable, "pg_dump not installed (postgresql-client-19)");
		var now = DateTimeOffset.UtcNow;
		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
			await db.BackupSettings.ExecuteDeleteAsync(Ct);
			db.BackupSettings.Add(new BackupSettings
			{
				Interval = BackupInterval.Daily,
				TimeOfDay = TimeOnly.FromDateTime(now.UtcDateTime.AddMinutes(-1)),
				Retention = 1,
				UpdatedAt = now.AddDays(-2),
			});
			await db.SaveChangesAsync(Ct);
		}

		await RunScheduledAsync(now);
		await RunScheduledAsync(now.AddSeconds(5)); // not due again
		// pretend a day passed: due once more, then pruned to one
		await Task.Delay(1100, Ct); // distinct file name (seconds)
		await RunScheduledAsync(now.AddDays(1));

		var autos = Directory.GetFiles(_factory.BackupDirectory, "auto-*");
		autos.Should().ContainSingle();
		using (var scope = _factory.Services.CreateScope())
		{
			var settings = await scope.ServiceProvider.GetRequiredService<AppDbContext>().BackupSettings.SingleAsync(Ct);
			settings.LastRunAt.Should().BeCloseTo(now.AddDays(1), TimeSpan.FromMilliseconds(1)); // postgres: µs
			settings.LastError.Should().BeNull();
		}
	}

	private async Task RunScheduledAsync(DateTimeOffset now)
	{
		using var scope = _factory.Services.CreateScope();
		await scope.ServiceProvider.GetRequiredService<BackupService>().RunScheduledAsync(now, Ct);
	}

	private async Task<MediaAsset> AddMediaAsync(string content)
	{
		var asset = new MediaAsset { StorageKey = $"{Guid.NewGuid():N}.png", FileName = $"{content}.png", ContentType = "image/png" };
		_factory.BlobStorage.Blobs[asset.StorageKey] = (System.Text.Encoding.UTF8.GetBytes(content), "image/png");
		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		db.MediaAssets.Add(asset);
		await db.SaveChangesAsync(Ct);
		return asset;
	}

	/// <summary>A 700x100 image with its variants, as an upload leaves it.</summary>
	private async Task<MediaAsset> AddPhotoAsync()
	{
		var photo = TestImages.Photo(700, 100);
		var asset = new MediaAsset { StorageKey = "", FileName = "photo.png", ContentType = "image/png" };
		asset.StorageKey = $"{asset.Id:N}.png";
		_factory.BlobStorage.Blobs[asset.StorageKey] = (photo, "image/png");
		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		db.MediaAssets.Add(asset);
		await db.SaveChangesAsync(Ct);
		(await scope.ServiceProvider.GetRequiredService<MediaVariantService>().CreateAsync(asset.Id, photo, Ct)).Should().BeTrue();
		return asset;
	}

	private static string[] VariantKeys(MediaAsset asset) =>
		new[] { 320, 640, 960 }.Select(width => MediaVariantService.KeyOf(asset.Id, width)).ToArray();

	private async Task<MediaAsset> WaitForVariantsAsync(Guid id)
	{
		var deadline = DateTime.UtcNow.AddSeconds(20);
		while (true)
		{
			using var scope = _factory.Services.CreateScope();
			var asset = await scope.ServiceProvider.GetRequiredService<AppDbContext>().MediaAssets.AsNoTracking()
				.SingleAsync(m => m.Id == id, Ct);
			if (asset.VariantsVersion == ImageVariants.Version || DateTime.UtcNow > deadline)
			{
				asset.VariantWidths.Should().Equal(320, 640, 960);
				return asset;
			}
			await Task.Delay(50, Ct);
		}
	}

	private async Task<List<string>> ArchivedMediaAsync(string name)
	{
		var keys = new List<string>();
		await BackupArchive.ScanAsync(Path.Combine(_factory.BackupDirectory, name), null, (key, _) =>
		{
			keys.Add(key);
			return Task.CompletedTask;
		}, Ct);
		return keys;
	}

	private async Task DeleteMediaAsync(MediaAsset asset)
	{
		_factory.BlobStorage.Blobs.TryRemove(asset.StorageKey, out _);
		using var scope = _factory.Services.CreateScope();
		await scope.ServiceProvider.GetRequiredService<AppDbContext>().MediaAssets
			.Where(m => m.Id == asset.Id).ExecuteDeleteAsync(Ct);
	}

	private async Task AddRefreshTokenAsync()
	{
		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		var staffId = await db.Staff.Select(s => s.Id).FirstAsync(Ct);
		db.RefreshTokens.Add(new RefreshToken
		{
			TokenHash = Guid.NewGuid().ToString("N"),
			UserType = UserType.Staff,
			StaffId = staffId,
			ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
		});
		await db.SaveChangesAsync(Ct);
	}

	private async Task<Guid> CreatePageAsync(string token, string title, Guid mediaId)
	{
		var response = await PagesApi(HttpMethod.Post, "", token, new JsonObject
		{
			["title"] = title,
			["blocks"] = JsonNode.Parse($$"""[{ "id": "i1", "name": "image", "attributes": { "mediaId": "{{mediaId}}" }, "innerBlocks": [] }]"""),
		});
		response.StatusCode.Should().Be(HttpStatusCode.Created);
		return (await response.Content.ReadFromJsonAsync<PageDetail>(Ct))!.Id;
	}

	private Task<HttpResponseMessage> PagesApi(HttpMethod method, string path, string token, JsonNode? body = null) =>
		BackupTestHelpers.SendAsync(_client, method, "/api/pages" + path, token, body, Ct);

	private Task<HttpResponseMessage> Send(HttpMethod method, string url, string token, JsonNode? body = null) =>
		BackupTestHelpers.SendAsync(_client, method, url, token, body, Ct);
}
