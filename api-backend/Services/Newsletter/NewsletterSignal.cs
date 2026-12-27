using System.Threading.Channels;

namespace api_backend.Services.Newsletter;

/// <summary>
/// Wakes the sleeping <see cref="NewsletterWorker"/>. Call after the commit. Assumes one API instance, like the render
/// queue.
/// </summary>
public sealed class NewsletterSignal
{
	private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(
		new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
	private long _version;

	/// <summary>Counts <see cref="Changed"/> calls: everybody's next mail has to be worked out again.</summary>
	public long Version => Interlocked.Read(ref _version);

	/// <summary>Some rows became due.</summary>
	public void Wake() => _wake.Writer.TryWrite(true);

	/// <summary>Emails, settings, a post's status or the whole database changed.</summary>
	public void Changed()
	{
		Interlocked.Increment(ref _version);
		Wake();
	}

	/// <summary>Returns on a wake-up or after <paramref name="timeout"/>.</summary>
	public async Task WaitAsync(TimeSpan timeout, CancellationToken ct)
	{
		using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
		timer.CancelAfter(timeout);
		try
		{
			await _wake.Reader.ReadAsync(timer.Token);
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			// timeout
		}
	}
}
