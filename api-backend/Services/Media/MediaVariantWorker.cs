using api_backend.Services.Backup;
using api_backend.Services.Rendering;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Media;

/// <summary>
/// Makes the missing variants in the background: at start (media from before variants existed, a raised
/// <see cref="ImageVariants.Version"/>), after a restore, and when an upload couldn't. Public pages show the originals
/// until then and are re-rendered once at the end.
/// </summary>
public sealed class MediaVariantWorker(
	MediaVariantQueue queue,
	BackupLock backupLock,
	IRenderQueue render,
	IServiceScopeFactory scopeFactory,
	ILogger<MediaVariantWorker> logger) : BackgroundService
{
	private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(1);

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		queue.Wake();
		while (await queue.Reader.WaitToReadAsync(stoppingToken))
		{
			while (queue.Reader.TryRead(out _)) { }
			try
			{
				if (await RunAsync(stoppingToken))
					continue;
			}
			catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
			{
				logger.LogError(e, "Resizing media failed.");
			}
			await Task.Delay(RetryDelay, stoppingToken);
			queue.Wake();
		}
	}

	/// <summary>False = some failed for a reason that may pass (storage, database): try again later.</summary>
	private async Task<bool> RunAsync(CancellationToken ct)
	{
		var (done, failed) = (0, 0);
		foreach (var id in await PendingAsync(ct))
		{
			while (backupLock.Restoring)
				await Task.Delay(TimeSpan.FromSeconds(1), ct);
			try
			{
				using var scope = scopeFactory.CreateScope();
				if (await scope.ServiceProvider.GetRequiredService<MediaVariantService>().CreateAsync(id, null, ct))
					done++;
			}
			catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
			{
				failed++;
				logger.LogWarning(e, "Resizing media {Id} failed.", id);
			}
		}
		if (done > 0)
		{
			logger.LogInformation("Resized {Count} media files ({Failed} failed).", done, failed);
			// stored HTML still shows the originals, so it stays servable until re-rendered
			render.Refresh();
		}
		return failed == 0;
	}

	private async Task<List<Guid>> PendingAsync(CancellationToken ct)
	{
		using var scope = scopeFactory.CreateScope();
		return await scope.ServiceProvider.GetRequiredService<AppDbContext>().MediaAssets
			.Where(m => m.VariantsVersion < ImageVariants.Version)
			.OrderByDescending(m => m.CreatedAt).Select(m => m.Id).ToListAsync(ct);
	}
}
