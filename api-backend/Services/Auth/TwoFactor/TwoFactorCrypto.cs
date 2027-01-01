using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace api_backend.Services.Auth.TwoFactor;

/// <summary>Bound from the "TwoFactor" section.</summary>
public class TwoFactorOptions
{
	public const string SectionName = "TwoFactor";
	public const int MinKeyLength = 32;

	/// <summary>
	/// Protects the 2FA data at rest. Not the JWT key: that one can be rotated any time (everyone signs in again), a new
	/// one here makes every admin set 2FA up again.
	/// </summary>
	public string Key { get; set; } = "";
}

/// <summary>
/// Keeps a stolen database or backup from being enough to log in: the apps' secrets are encrypted, the recovery codes
/// keyed hashes, both with keys derived from <see cref="TwoFactorOptions.Key"/>, which is only in the environment.
/// </summary>
public class TwoFactorCrypto
{
	private readonly byte[] _secretKey;
	private readonly byte[] _recoveryKey;

	public TwoFactorCrypto(IOptions<TwoFactorOptions> options)
	{
		var key = Encoding.UTF8.GetBytes(options.Value.Key);
		_secretKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, key, 32, info: "cms-2fa-secret"u8.ToArray());
		_recoveryKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, key, 32, info: "cms-2fa-recovery"u8.ToArray());
	}

	/// <summary>AES-GCM, bound to the account: another account's row can't be given this secret.</summary>
	public string Protect(Guid staffId, byte[] secret)
	{
		var data = new byte[Nonce + Tag + secret.Length];
		RandomNumberGenerator.Fill(data.AsSpan(0, Nonce));
		using var aes = new AesGcm(_secretKey, Tag);
		aes.Encrypt(data.AsSpan(0, Nonce), secret, data.AsSpan(Nonce + Tag), data.AsSpan(Nonce, Tag), staffId.ToByteArray());
		return Convert.ToBase64String(data);
	}

	/// <summary>Null without a value, or when it was made with another key (a backup of another server).</summary>
	public byte[]? Unprotect(Guid staffId, string? value)
	{
		if (value is null) return null;
		try
		{
			var data = Convert.FromBase64String(value);
			if (data.Length <= Nonce + Tag) return null;
			var secret = new byte[data.Length - Nonce - Tag];
			using var aes = new AesGcm(_secretKey, Tag);
			aes.Decrypt(data.AsSpan(0, Nonce), data.AsSpan(Nonce + Tag), data.AsSpan(Nonce, Tag), secret, staffId.ToByteArray());
			return secret;
		}
		catch (Exception e) when (e is CryptographicException or FormatException)
		{
			return null;
		}
	}

	public string HashRecoveryCode(Guid staffId, string normalizedCode) =>
		Convert.ToHexString(HMACSHA256.HashData(_recoveryKey, Encoding.UTF8.GetBytes($"{staffId:N}:{normalizedCode}")));

	private const int Nonce = 12;
	private const int Tag = 16;
}
