using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace api_backend.Services.Auth.TwoFactor;

/// <summary>
/// Codes of an authenticator app (TOTP, RFC 6238): app and server share a secret, both derive the code from it and the
/// current 30-second step. SHA-1, 6 digits and 30 s because that's what every app supports.
/// </summary>
public static class Totp
{
	public const int SecretBytes = 20;
	private const int StepSeconds = 30;
	private const string Base32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

	public static long StepAt(DateTimeOffset time) => time.ToUnixTimeSeconds() / StepSeconds;

	public static string Code(byte[] secret, long step)
	{
		Span<byte> message = stackalloc byte[8];
		BinaryPrimitives.WriteInt64BigEndian(message, step);
		Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
		HMACSHA1.HashData(secret, message, hash);
		// "dynamic truncation": the last half byte says where to read
		var number = BinaryPrimitives.ReadInt32BigEndian(hash[(hash[^1] & 0xf)..]) & 0x7fffffff;
		return (number % 1_000_000).ToString("D6");
	}

	/// <summary>
	/// The step <paramref name="code"/> belongs to, one step of clock difference allowed; null if wrong or not newer than
	/// <paramref name="lastStep"/> (each code works once).
	/// </summary>
	public static long? Match(byte[] secret, string code, DateTimeOffset now, long? lastStep)
	{
		var given = Encoding.UTF8.GetBytes(code);
		long? match = null;
		for (var step = StepAt(now) - 1; step <= StepAt(now) + 1; step++)
			if (CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Code(secret, step)), given) && !(step <= lastStep))
				match ??= step;
		return match;
	}

	/// <summary>The secret as people type it into an app.</summary>
	public static string ToBase32(byte[] data)
	{
		var text = new StringBuilder();
		int buffer = 0, bits = 0;
		foreach (var b in data)
		{
			buffer = (buffer << 8) | b;
			for (bits += 8; bits >= 5; bits -= 5)
				text.Append(Base32[(buffer >> (bits - 5)) & 31]);
			buffer &= (1 << bits) - 1;
		}
		if (bits > 0)
			text.Append(Base32[(buffer << (5 - bits)) & 31]);
		return text.ToString();
	}

	/// <summary>What the QR code holds.</summary>
	public static string Uri(string issuer, string account, byte[] secret) =>
		$"otpauth://totp/{System.Uri.EscapeDataString(issuer)}:{System.Uri.EscapeDataString(account)}" +
		$"?secret={ToBase32(secret)}&issuer={System.Uri.EscapeDataString(issuer)}";
}
