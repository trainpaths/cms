namespace api_backend.Models.Auth;

/// <summary>Logs a staff member in once without their authenticator app (lost phone). Only a keyed hash is stored.</summary>
public class StaffRecoveryCode
{
	public Guid Id { get; set; } = Guid.NewGuid();

	public Guid StaffId { get; set; }
	public Staff Staff { get; set; } = null!;

	public required string CodeHash { get; set; }
	public DateTimeOffset? UsedAt { get; set; }
}
