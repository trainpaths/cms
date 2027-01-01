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
		// locked before it is read: a set-up confirmed at the same moment must not survive
		await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM staff WHERE "Email" = {address} FOR NO KEY UPDATE""", ct);
		if (await db.Staff.FirstOrDefaultAsync(s => s.Email == address, ct) is not { } staff) return false;

		var now = DateTimeOffset.UtcNow;
		staff.ClearTwoFactor();
		staff.SessionsEndedAt = staff.UpdatedAt = now;
		await db.SaveChangesAsync(ct);
		await db.StaffRecoveryCodes.Where(c => c.StaffId == staff.Id).ExecuteDeleteAsync(ct);
		// revoked, not deleted: their addresses are the known networks of the password lock
		await db.RefreshTokens.Where(t => t.StaffId == staff.Id && t.RevokedAt == null)
			.ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
		await db.VerificationTokens.Where(t => t.StaffId == staff.Id).ExecuteDeleteAsync(ct);
		await tx.CommitAsync(ct);
		return true;
	}
}
