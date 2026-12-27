using api_backend.Services.Email;
using AwesomeAssertions;
using MailKit.Security;
using MimeKit;

namespace api_backend.Tests.Unit.Services;

public class MailKitEmailSenderTests
{
	[Theory]
	[InlineData(587, "user", SecureSocketOptions.StartTls)]
	[InlineData(25, "user", SecureSocketOptions.StartTls)]
	[InlineData(465, "user", SecureSocketOptions.SslOnConnect)]
	[InlineData(465, null, SecureSocketOptions.SslOnConnect)]
	[InlineData(1025, "", SecureSocketOptions.StartTlsWhenAvailable)]
	public void ALogin_NeedsTls(int port, string? user, SecureSocketOptions expected) =>
		MailKitEmailSender.SocketOptions(new EmailOptions { Host = "mail.test", Port = port, User = user })
			.Should().Be(expected);

	[Fact]
	public void Html_GoesNextToTheText_WithTheHeaders()
	{
		var mime = MailKitEmailSender.ToMime(new EmailMessage("a@example.com", "Hi", "text", "<p>html</p>",
			new Dictionary<string, string> { ["List-Unsubscribe"] = "<https://site.test/u>" }), new EmailOptions());

		mime.Body.Should().BeOfType<MultipartAlternative>();
		mime.TextBody.Should().Be("text");
		mime.HtmlBody.Should().Be("<p>html</p>");
		mime.Headers["List-Unsubscribe"].Should().Be("<https://site.test/u>");
	}

	[Fact]
	public void TextOnly_StaysPlain() =>
		MailKitEmailSender.ToMime(new EmailMessage("a@example.com", "Hi", "text"), new EmailOptions())
			.Body.Should().BeOfType<TextPart>();
}
