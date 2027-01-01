using System.Text;
using api_backend.Services.Auth.TwoFactor;
using AwesomeAssertions;
using Microsoft.Extensions.Options;

namespace api_backend.Tests.Unit.Services;

public class TotpTests
{
	private static readonly byte[] Secret = Encoding.ASCII.GetBytes("12345678901234567890");

	/// <summary>Test vectors of RFC 6238, appendix B (SHA-1), last 6 digits.</summary>
	[Theory]
	[InlineData(59, "287082")]
	[InlineData(1111111109, "081804")]
	[InlineData(1111111111, "050471")]
	[InlineData(1234567890, "005924")]
	[InlineData(2000000000, "279037")]
	[InlineData(20000000000, "353130")]
	public void Code_MatchesTheStandard(long seconds, string code) =>
		Totp.Code(Secret, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(seconds))).Should().Be(code);

	[Fact]
	public void Match_AllowsOneStepOfClockDifference_AndEachCodeOnce()
	{
		var now = DateTimeOffset.UtcNow;
		var step = Totp.StepAt(now);
		foreach (var near in new[] { step - 1, step, step + 1 })
			Totp.Match(Secret, Totp.Code(Secret, near), now, null).Should().Be(near);
		Totp.Match(Secret, Totp.Code(Secret, step - 2), now, null).Should().BeNull();
		Totp.Match(Secret, Totp.Code(Secret, step + 2), now, null).Should().BeNull();
		Totp.Match(Secret, Totp.Code(Secret, step), now, step).Should().BeNull("it was used");
		Totp.Match(Secret, "", now, null).Should().BeNull();
	}

	[Fact]
	public void Secret_IsBase32_InTheAppsFormat()
	{
		Totp.ToBase32(Encoding.ASCII.GetBytes("foobar")).Should().Be("MZXW6YTBOI"); // RFC 4648
		Totp.Uri("example.com", "a+b@c.d", Secret).Should()
			.Be("otpauth://totp/example.com:a%2Bb%40c.d?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&issuer=example.com");
	}

	[Fact]
	public void EncryptedSecret_OpensOnlyForItsAccountAndKey()
	{
		var id = Guid.NewGuid();
		var crypto = Crypto("key-one-key-one-key-one-key-one-");
		var stored = crypto.Protect(id, Secret);
		crypto.Unprotect(id, stored).Should().Equal(Secret);
		crypto.Protect(id, Secret).Should().NotBe(stored, "every encryption has its own nonce");
		crypto.Unprotect(Guid.NewGuid(), stored).Should().BeNull();
		Crypto("key-two-key-two-key-two-key-two-").Unprotect(id, stored).Should().BeNull();
		crypto.Unprotect(id, "not encrypted").Should().BeNull();
	}

	[Theory]
	[InlineData(4, null)]
	[InlineData(5, 1)]
	[InlineData(6, 2)]
	[InlineData(8, 8)]
	[InlineData(9, 15)]
	[InlineData(5000, 15)]
	public void Lockout_DoublesUpTo15Minutes(int failures, int? minutes)
	{
		var now = DateTimeOffset.UtcNow;
		LoginLockout.Until(failures, now).Should().Be(minutes is { } m ? now.AddMinutes(m) : null);
	}

	private static TwoFactorCrypto Crypto(string key) => new(Options.Create(new TwoFactorOptions { Key = key }));
}
