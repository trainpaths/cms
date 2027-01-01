using System.Linq.Expressions;
using api_backend.Models.Auth;
using api_backend.Models.Auth.JWT;
using api_backend.Models.Dto;
using api_backend.Services.Auth.JWT;
using api_backend.Services.Auth.TwoFactor;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Auth;

/// <summary>
/// Managing other people's accounts (Profile → Users): staff by super admins, customer logins by staff. Creating staff
/// is <see cref="StaffAuthService.RegisterAsync"/>. Nobody can lock themselves out: the acting super admin can't demote,
/// block, delete or reset their own account, so an active super admin always remains.
/// </summary>
public class UserAdminService(AppDbContext db, PasswordHashService hasher, RefreshTokenService refreshTokens, TwoFactorService twoFactor)
{
	private static readonly Expression<Func<Customer, CustomerUser>> ToCustomerUser = c =>
		new CustomerUser(c.Id, c.Email, c.DisplayName, c.IsEmailConfirmed, c.IsActive, c.CreatedAt, c.LastLoginAt);

	private IQueryable<Staff> StaffWithRoles => db.Staff.Include(s => s.StaffRoles).ThenInclude(sr => sr.Role);

	public async Task<List<StaffUser>> ListStaffAsync(CancellationToken ct = default) =>
		(await StaffWithRoles.AsNoTracking().OrderBy(s => s.Email).ToListAsync(ct)).ConvertAll(ToStaffUser);

	public async Task<ServiceResult<StaffUser>> UpdateStaffAsync(
		Guid id, UpdateStaffUserRequest req, Guid actorId, CancellationToken ct = default)
	{
		var staff = await StaffWithRoles.FirstOrDefaultAsync(s => s.Id == id, ct);
		if (staff is null) return ServiceResult.NotFound;

		var roleChanges = req.IsSuperAdmin is { } superAdmin && superAdmin != IsSuperAdmin(staff);
		var blocks = req.IsActive == false && staff.IsActive;
		if (id == actorId && (roleChanges || blocks))
			return ServiceResult.Invalid("You can't block yourself or change your own role.");

		if (req.Email is not null)
		{
			var email = req.Email.Trim().ToLowerInvariant();
			if (await db.Staff.AnyAsync(s => s.Email == email && s.Id != id, ct)) return EmailTaken();
			staff.Email = email;
		}
		if (req.DisplayName is not null)
			staff.DisplayName = string.IsNullOrWhiteSpace(req.DisplayName) ? null : req.DisplayName.Trim();
		if (req.IsActive is { } active) staff.IsActive = active;
		if (roleChanges) await SwapRoleAsync(staff, req.IsSuperAdmin!.Value, ct);
		staff.UpdatedAt = DateTimeOffset.UtcNow;

		try
		{
			await db.SaveChangesAsync(ct);
		}
		catch (DbUpdateException ex) when (ex.IsUniqueViolation())
		{
			return EmailTaken(); // concurrent change to the same email
		}

		// after the save: a login in between would survive the other order
		if (roleChanges || blocks) await refreshTokens.RevokeAllAsync(UserType.Staff, id, ct);
		return ServiceResult.Ok(ToStaffUser(staff));
	}

	/// <summary>Sets a temporary password: ends the sessions, the owner must replace it at the next login.</summary>
	public async Task<ServiceResult<StaffUser>> SetStaffPasswordAsync(
		Guid id, string password, Guid actorId, CancellationToken ct = default)
	{
		if (id == actorId)
			return ServiceResult.Invalid("Change your own password under Profile.");

		var staff = await StaffWithRoles.FirstOrDefaultAsync(s => s.Id == id, ct);
		if (staff is null) return ServiceResult.NotFound;

		staff.PasswordHash = hasher.Hash(password);
		staff.MustChangePassword = true;
		staff.FailedPasswords = 0;
		staff.PasswordLockedUntil = null;
		staff.UpdatedAt = DateTimeOffset.UtcNow;
		await refreshTokens.SaveAndRevokeAllAsync(UserType.Staff, id, ct);
		return ServiceResult.Ok(ToStaffUser(staff));
	}

	/// <summary>For a lost phone: ends the sessions, the next login sets 2FA up again.</summary>
	public async Task<ServiceResult<StaffUser>> ResetTwoFactorAsync(Guid id, Guid actorId, CancellationToken ct = default)
	{
		if (id == actorId)
			return ServiceResult.Invalid("Set up your own new phone under Profile.");

		var staff = await StaffWithRoles.FirstOrDefaultAsync(s => s.Id == id, ct);
		if (staff is null) return ServiceResult.NotFound;
		await twoFactor.ResetAsync(staff, ct);
		return ServiceResult.Ok(ToStaffUser(staff));
	}

	public Task<bool> IsSuperAdminAsync(Guid id, CancellationToken ct = default) =>
		db.StaffRoles.AnyAsync(sr => sr.StaffId == id && sr.Role.Name == StaffBootstrapper.SuperAdminRole, ct);

	/// <summary>Sessions go with the account (cascade); pages, media and menus stay, without their author.</summary>
	public async Task<ServiceResult<bool>> DeleteStaffAsync(Guid id, Guid actorId, CancellationToken ct = default)
	{
		if (id == actorId)
			return ServiceResult.Invalid("You can't delete your own account.");
		return Deleted(await db.Staff.Where(s => s.Id == id).ExecuteDeleteAsync(ct));
	}

	/// <summary>Newest first; <paramref name="search"/> matches part of the email or display name.</summary>
	public async Task<CustomerUserPage> ListCustomersAsync(
		string? search, int page, int pageSize, CancellationToken ct = default)
	{
		var customers = db.Customers.AsNoTracking();
		if (!string.IsNullOrWhiteSpace(search))
		{
			var pattern = $"%{EscapeLike(search.Trim())}%";
			customers = customers.Where(c =>
				EF.Functions.ILike(c.Email, pattern, "\\") || EF.Functions.ILike(c.DisplayName!, pattern, "\\"));
		}

		var total = await customers.CountAsync(ct);
		var items = await customers
			.OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id)
			.Skip((page - 1) * pageSize).Take(pageSize)
			.Select(ToCustomerUser)
			.ToListAsync(ct);
		return new CustomerUserPage(items, total);
	}

	public async Task<ServiceResult<CustomerUser>> SetCustomerActiveAsync(
		Guid id, bool active, CancellationToken ct = default)
	{
		var updated = await db.Customers.Where(c => c.Id == id).ExecuteUpdateAsync(s => s
			.SetProperty(c => c.IsActive, active)
			.SetProperty(c => c.UpdatedAt, DateTimeOffset.UtcNow), ct);
		if (updated == 0) return ServiceResult.NotFound;

		if (!active) await refreshTokens.RevokeAllAsync(UserType.Customer, id, ct);
		var customer = await db.Customers.Where(c => c.Id == id).Select(ToCustomerUser).FirstOrDefaultAsync(ct);
		return customer is null
			? ServiceResult.NotFound
			: ServiceResult.Ok(customer);
	}

	public async Task<ServiceResult<bool>> DeleteCustomerAsync(Guid id, CancellationToken ct = default) =>
		Deleted(await db.Customers.Where(c => c.Id == id).ExecuteDeleteAsync(ct));

	// other roles (a site's own) stay
	private async Task SwapRoleAsync(Staff staff, bool superAdmin, CancellationToken ct)
	{
		var (add, remove) = superAdmin
			? (StaffBootstrapper.SuperAdminRole, StaffAuthService.DefaultRole)
			: (StaffAuthService.DefaultRole, StaffBootstrapper.SuperAdminRole);
		foreach (var old in staff.StaffRoles.Where(sr => sr.Role.Name == remove).ToList())
			staff.StaffRoles.Remove(old);
		if (staff.StaffRoles.All(sr => sr.Role.Name != add))
			staff.StaffRoles.Add(new StaffRole { Staff = staff, Role = await db.Roles.FirstAsync(r => r.Name == add, ct) });
	}

	private static bool IsSuperAdmin(Staff staff) =>
		staff.StaffRoles.Any(sr => sr.Role.Name == StaffBootstrapper.SuperAdminRole);

	private static StaffUser ToStaffUser(Staff s) =>
		new(s.Id, s.Email, s.DisplayName, s.StaffRoles.Select(sr => sr.Role.Name).Order().ToArray(), IsSuperAdmin(s),
			s.IsActive, s.MustChangePassword, s.TotpConfirmedAt is not null, s.CreatedAt, s.LastLoginAt);

	private static ServiceResult<StaffUser> EmailTaken() =>
		ServiceResult.Conflict("Another admin already uses this email.");

	private static ServiceResult<bool> Deleted(int rows) =>
		rows == 0 ? ServiceResult.NotFound : ServiceResult.Ok(true);

	private static string EscapeLike(string text) =>
		text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
