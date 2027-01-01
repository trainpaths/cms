using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Auth.TwoFactor;

/// <summary>
/// <c>docker compose exec api dotnet api-backend.dll --reset-2fa mail@example.com</c>: the way back for the only super
/// admin without phone and recovery codes. Whoever can run it controls the server anyway.
/// </summary>
public static class TwoFactorResetCommand
{
	public const string Switch = "--reset-2fa";

	public static async Task<bool> RunAsync(string connection, string email, CancellationToken ct = default)
	{
		await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options);
		var address = email.Trim().ToLowerInvariant();
		await using var tx = await db.Database.BeginTransactionAsync(ct);
		var found = await db.Staff.Where(s => s.Email == address).ExecuteUpdateAsync(s => s
			.SetProperty(x => x.TotpSecret, (string?)null)
			.SetProperty(x => x.TotpPendingSecret, (string?)null)
			.SetProperty(x => x.TotpConfirmedAt, (DateTimeOffset?)null)
			.SetProperty(x => x.TotpLastStep, (long?)null)
			.SetProperty(x => x.FailedCodes, 0)
			.SetProperty(x => x.CodesLockedUntil, (DateTimeOffset?)null)
			.SetProperty(x => x.FailedPasswords, 0)
			.SetProperty(x => x.PasswordLockedUntil, (DateTimeOffset?)null), ct);
		if (found == 0) return false;
		await db.StaffRecoveryCodes.Where(c => c.Staff.Email == address).ExecuteDeleteAsync(ct);
		await db.RefreshTokens.Where(t => t.Staff!.Email == address).ExecuteDeleteAsync(ct);
		await db.VerificationTokens.Where(t => t.Staff!.Email == address).ExecuteDeleteAsync(ct);
		await tx.CommitAsync(ct);
		return true;
	}
}
