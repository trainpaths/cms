using api_backend.Services.Backup;
using api_backend.Services.Cms;
using api_backend.Services.Email;
using api_backend.Services.Rendering;
using Microsoft.Extensions.Options;

namespace api_backend.Services.Newsletter;

/// <summary>
/// Sends the newsletter in the background. Sleeps until the next mail is due (<see cref="BatchOutcome.NextDueAt"/>) or a
/// change wakes it (<see cref="NewsletterSignal"/>): with nothing to send it asks the database once an hour.
/// </summary>
public sealed class NewsletterWorker(
	NewsletterSignal signal,
	CmsConfig cms,
	IRendererClient renderer,
	IEmailSender sender,
	BackupLock backupLock,
	IServiceScopeFactory scopeFactory,
	IOptions<NewsletterOptions> options,
	ILogger<NewsletterWorker> logger) : BackgroundService
{
	private static readonly TimeSpan LongestSleep = TimeSpan.FromHours(1);
	private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(1);

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		if (!cms.Newsletter.Enabled)
			return;
		if (!renderer.Enabled || !sender.Delivers)
		{
			// nothing is marked as sent: everything goes out once both are there
			logger.LogWarning("Newsletter: nothing is sent without {Missing}.", sender.Delivers ? "a renderer (Renderer:BaseUrl)" : "SMTP (Email:Host)");
			return;
		}

		// -1: work everything out once at start (the config may have changed)
		var scheduled = -1L;
		var sleep = TimeSpan.Zero;
		while (!stoppingToken.IsCancellationRequested)
		{
			await signal.WaitAsync(sleep, stoppingToken);
			if (backupLock.Restoring)
			{
				sleep = TimeSpan.FromSeconds(5);
				continue;
			}
			var pause = TimeSpan.Zero;
			try
			{
				using var scope = scopeFactory.CreateScope();
				var mailer = scope.ServiceProvider.GetRequiredService<NewsletterMailer>();
				var version = signal.Version;
				if (version != scheduled)
				{
					await mailer.RescheduleAsync(stoppingToken);
					scheduled = version;
				}
				var batch = await mailer.SendDueAsync(stoppingToken);
				if (batch.Attempts > 0)
					pause = TimeSpan.FromSeconds(options.Value.BatchIntervalSeconds);
				sleep = batch.Failed ? RetryDelay : Until(batch.NextDueAt);
			}
			catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
			{
				logger.LogError(e, "Newsletter batch failed.");
				sleep = RetryDelay;
			}
			// the pace holds whoever wakes us
			await Task.Delay(pause, stoppingToken);
			sleep = sleep > pause ? sleep - pause : TimeSpan.Zero;
		}
	}

	private static TimeSpan Until(DateTimeOffset? due)
	{
		var wait = due - DateTimeOffset.UtcNow ?? LongestSleep;
		return wait < TimeSpan.Zero ? TimeSpan.Zero : wait > LongestSleep ? LongestSleep : wait;
	}
}
