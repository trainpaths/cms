using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace api_backend.Services.Email;

/// <summary>
/// Real SMTP delivery via MailKit. Registered when <c>Email:Host</c> is configured. Authenticates only when a user is set
/// (anonymous relays are allowed), and then only over TLS.
/// </summary>
public class MailKitEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
	private readonly EmailOptions _o = options.Value;

	public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
	{
		await using var session = await OpenAsync(ct);
		await session.SendAsync(message, ct);
	}

	public async Task<IEmailSession> OpenAsync(CancellationToken ct = default)
	{
		var client = new SmtpClient();
		try
		{
			await client.ConnectAsync(_o.Host, _o.Port, SocketOptions(_o), ct);
			if (HasLogin(_o))
				await client.AuthenticateAsync(_o.User!, _o.Password ?? string.Empty, ct);
			return new Session(client, _o);
		}
		catch
		{
			client.Dispose();
			throw;
		}
	}

	private static bool HasLogin(EmailOptions o) => !string.IsNullOrWhiteSpace(o.User);

	/// <summary>
	/// Port 465 speaks TLS from the start. Else STARTTLS: required with a login ("when available" would send the password
	/// in clear text as soon as someone in between strips the server's offer), optional without one.
	/// </summary>
	public static SecureSocketOptions SocketOptions(EmailOptions o) =>
		o.Port == 465 ? SecureSocketOptions.SslOnConnect
		: HasLogin(o) ? SecureSocketOptions.StartTls
		: SecureSocketOptions.StartTlsWhenAvailable;

	public static MimeMessage ToMime(EmailMessage message, EmailOptions o)
	{
		var mime = new MimeMessage();
		mime.From.Add(new MailboxAddress(o.FromName ?? o.From, o.From));
		mime.To.Add(MailboxAddress.Parse(message.To));
		mime.Subject = message.Subject;
		foreach (var (name, value) in message.Headers ?? new Dictionary<string, string>())
			mime.Headers.Add(name, value);
		var text = new TextPart("plain") { Text = message.Body };
		mime.Body = message.Html is null
			? text
			: new MultipartAlternative { text, new TextPart("html") { Text = message.Html } };
		return mime;
	}

	private sealed class Session(SmtpClient client, EmailOptions o) : IEmailSession
	{
		public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
		{
			try
			{
				await client.SendAsync(new SendRequest(ToMime(message, o)), ct);
			}
			// 421 = the server is closing the connection, whatever the command was
			catch (SmtpCommandException e) when (e.StatusCode != SmtpStatusCode.ServiceNotAvailable
				&& e.ErrorCode is SmtpErrorCode.RecipientNotAccepted or SmtpErrorCode.MessageNotAccepted)
			{
				throw new EmailRejectedException(e.Message, e);
			}
		}

		public async ValueTask DisposeAsync()
		{
			try
			{
				if (client.IsConnected)
					await client.DisconnectAsync(true, CancellationToken.None);
			}
			catch (Exception)
			{
				// the mails are out; a server that hangs up first is no error
			}
			client.Dispose();
		}
	}
}
