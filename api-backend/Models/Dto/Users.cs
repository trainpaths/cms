using System.ComponentModel.DataAnnotations;

namespace api_backend.Models.Dto;

/// <summary>A staff account as super admins see it (Profile → Users).</summary>
public record StaffUser(
	Guid Id,
	string Email,
	string? DisplayName,
	string[] Roles,
	bool IsSuperAdmin,
	bool IsActive,
	bool MustChangePassword,
	bool TwoFactorEnabled,
	DateTimeOffset CreatedAt,
	DateTimeOffset? LastLoginAt);

/// <summary>Partial: null = unchanged. An empty <see cref="DisplayName"/> clears it.</summary>
public record UpdateStaffUserRequest(
	[EmailAddress, MaxLength(256)] string? Email,
	[MaxLength(128)] string? DisplayName,
	bool? IsSuperAdmin,
	bool? IsActive);

public record SetStaffPasswordRequest(
	[Required, MinLength(PasswordMinLength.Staff), MaxLength(128)] string Password);

/// <summary>A customer login of the public site.</summary>
public record CustomerUser(
	Guid Id,
	string Email,
	string? DisplayName,
	bool IsEmailConfirmed,
	bool IsActive,
	DateTimeOffset CreatedAt,
	DateTimeOffset? LastLoginAt);

/// <summary>One page of the list; <see cref="Total"/> counts every match.</summary>
public record CustomerUserPage(List<CustomerUser> Items, int Total);

public record UpdateCustomerUserRequest(
	[Required] bool? IsActive);
