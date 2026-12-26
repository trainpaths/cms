using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Media;

/// <summary>Wakes the <see cref="MediaVariantWorker"/> and limits image processing (memory): one image at a time.</summary>
public sealed class MediaVariantQueue
{
	private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(
		new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

	/// <summary>Held while an image is decoded and resized, by uploads and the background job alike.</summary>
	public SemaphoreSlim Gate { get; } = new(1, 1);

	public ChannelReader<bool> Reader => _wake.Reader;

	/// <summary>Some media rows need variants (<c>VariantsVersion</c> below the current one).</summary>
	public void Wake() => _wake.Writer.TryWrite(true);
}

/// <summary>
/// Creates, stores and deletes the resized WebP files of media assets (<see cref="ImageVariants"/>). The row says which
/// exist, so pages never link to a missing one; until then they use the original.
/// </summary>
public sealed class MediaVariantService(
	AppDbContext db,
	IBlobStorage blobs,
	MediaVariantQueue queue,
	ILogger<MediaVariantService> logger)
{
	public static string KeyOf(Guid id, int step) => $"{id:N}-{step}.webp";

	/// <summary>Never throws: on failure (storage down, request aborted) the background job takes over.</summary>
	public async Task CreateOrQueueAsync(Guid id, byte[] original, CancellationToken ct)
	{
		try
		{
			await CreateAsync(id, original, ct);
		}
		catch (Exception e)
		{
			if (e is not OperationCanceledException)
				logger.LogWarning(e, "Resizing media {Id} failed, the background job retries.", id);
			queue.Wake();
		}
	}

	/// <summary>
	/// Stores the variants and records size + widths in the row. An image that can't be resized counts as done
	/// (none). False = nothing changed: already done, or deleted meanwhile.
	/// </summary>
	/// <param name="original">null = read from storage</param>
	public async Task<bool> CreateAsync(Guid id, byte[]? original, CancellationToken ct)
	{
		await queue.Gate.WaitAsync(ct);
		try
		{
			// checked inside the gate: an upload and the job may both want this one
			var key = await db.MediaAssets.Where(m => m.Id == id && m.VariantsVersion < ImageVariants.Version)
				.Select(m => m.StorageKey).FirstOrDefaultAsync(ct);
			if (key is null)
				return false;

			original ??= await ReadAsync(key, ct);
			var (size, files) = original is null
				? (null, [])
				: await Task.Run(() => (ImageVariants.ReadSize(original), ImageVariants.Create(original)), ct);
			try
			{
				foreach (var file in files)
				{
					using var content = new MemoryStream(file.Data);
					await blobs.PutAsync(KeyOf(id, file.Step), content, "image/webp", ct);
				}
				var widths = files.Select(f => f.Step).ToArray();
				var updated = await db.MediaAssets.Where(m => m.Id == id).ExecuteUpdateAsync(set => set
					.SetProperty(m => m.Width, size == null ? null : size.Value.Width)
					.SetProperty(m => m.Height, size == null ? null : size.Value.Height)
					.SetProperty(m => m.VariantWidths, widths)
					.SetProperty(m => m.VariantsVersion, ImageVariants.Version), ct);
				if (updated > 0)
					return true;
			}
			catch
			{
				// the row may be gone (deleted, or replaced by a restore): leave no files nobody would delete
				await TryDeleteFilesAsync(id);
				throw;
			}
			await TryDeleteFilesAsync(id); // deleted while resizing
			return false;
		}
		finally
		{
			queue.Gate.Release();
		}
	}

	/// <summary>Every possible variant, whatever the row says (deleting a missing key succeeds).</summary>
	public async Task DeleteFilesAsync(Guid id, CancellationToken ct)
	{
		foreach (var step in ImageVariants.Widths)
			await blobs.DeleteAsync(KeyOf(id, step), ct);
	}

	private async Task TryDeleteFilesAsync(Guid id)
	{
		try
		{
			await DeleteFilesAsync(id, CancellationToken.None);
		}
		catch (Exception e)
		{
			logger.LogWarning(e, "Orphaned variants of media {Id}.", id);
		}
	}

	private async Task<byte[]?> ReadAsync(string key, CancellationToken ct)
	{
		await using var blob = await blobs.GetAsync(key, ct);
		if (blob is null)
			return null;
		using var buffer = new MemoryStream();
		await blob.Content.CopyToAsync(buffer, ct);
		return buffer.ToArray();
	}
}
