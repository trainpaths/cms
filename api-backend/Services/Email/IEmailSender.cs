namespace api_backend.Services.Email;

/// <summary>
/// Provider-agnostic email seam. The default <see cref="ConsoleEmailSender"/> logs the rendered
/// message so the whole verification/reset flow can be exercised without SMTP; <see
/// cref="MailKitEmailSender"/> is selected when SMTP config (<c>Email:Host</c>) is present.
/// </summary>
public interface IEmailSender
{
	/// <summary>False = mails go nowhere (no SMTP configured).</summary>
	bool Delivers => true;

	/// <exception cref="EmailRejectedException">the server refused this recipient; other mails may still work</exception>
	Task SendAsync(EmailMessage message, CancellationToken ct = default);

	/// <summary>For several mails in a row: one server connection for all of them.</summary>
	Task<IEmailSession> OpenAsync(CancellationToken ct = default) =>
		Task.FromResult<IEmailSession>(new PassThroughSession(this));

	private sealed class PassThroughSession(IEmailSender sender) : IEmailSession
	{
		public Task SendAsync(EmailMessage message, CancellationToken ct = default) => sender.SendAsync(message, ct);
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}

public interface IEmailSession : IAsyncDisposable
{
	/// <inheritdoc cref="IEmailSender.SendAsync"/>
	Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

/// <summary>
/// The mail server refused this recipient or message. Any other exception of a sender is about the server itself (down,
/// login or sender address refused): the next mail would fail too.
/// </summary>
public sealed class EmailRejectedException(string message, Exception? inner = null) : Exception(message, inner);
