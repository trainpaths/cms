using api_backend.Models.Dto;
using api_backend.Services;
using api_backend.Services.Auth;
using api_backend.Services.Auth.TwoFactor;
using api_backend.Services.Email;
using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace api_backend.Tests.Unit.Services;

/// <summary>Logins that succeed take the account's row lock, which needs Postgres: Integration/StaffAuthTests, TwoFactorTests.</summary>
public class StaffAuthServiceTests : AuthServiceTestBase
{
	private StaffAuthService CreateSut(AppDbContext db) => new(db, Hasher, Tokens, RefreshTokens(db),
		new TwoFactorService(db, new TwoFactorCrypto(Options.Create(new TwoFactorOptions { Key = new string('k', 32) })),
			RefreshTokens(db), Options.Create(new EmailOptions()), NullLogger<TwoFactorService>.Instance),
		NullLogger<StaffAuthService>.Instance);

	private static StaffRegisterRequest Request(string email, string[]? roles = null, string? org = null) =>
		new(email, "password123", "Test", org, roles);

	[Fact]
	public async Task RegisterAsync_NormalizesEmail()
	{
		using var db = TestDbContextFactory.Create();

		var result = await CreateSut(db).RegisterAsync(Request("  TEST@EXAMPLE.COM  "), Ct);

		result.Value!.Email.Should().Be("test@example.com");
	}

	[Fact]
	public async Task RegisterAsync_DuplicateEmail_IsAConflict()
	{
		using var db = TestDbContextFactory.Create();
		var sut = CreateSut(db);

		await sut.RegisterAsync(Request("dupe@test.com"), Ct);
		var result = await sut.RegisterAsync(Request("dupe@test.com"), Ct);

		result.Error.Should().Be(ServiceError.Conflict);
	}

	[Fact]
	public async Task RegisterAsync_DoesNotIssueTokens()
	{
		using var db = TestDbContextFactory.Create();

		await CreateSut(db).RegisterAsync(Request("notokens@test.com"), Ct);

		db.RefreshTokens.Should().BeEmpty();
	}

	[Fact]
	public async Task RegisterAsync_AssignsRequestedRoles()
	{
		using var db = TestDbContextFactory.Create();

		var result = await CreateSut(db).RegisterAsync(Request("roles@test.com", ["super_admin", "staff"]), Ct);

		result.Value!.Roles.Should().BeEquivalentTo("super_admin", "staff");
	}

	[Fact]
	public async Task RegisterAsync_DefaultsToStaffRole()
	{
		using var db = TestDbContextFactory.Create();

		var result = await CreateSut(db).RegisterAsync(Request("default@test.com"), Ct);

		result.Value!.Roles.Should().BeEquivalentTo("staff");
	}

	[Fact]
	public async Task RegisterAsync_UnknownRole_CreatesNothing()
	{
		using var db = TestDbContextFactory.Create();

		var result = await CreateSut(db).RegisterAsync(Request("ignore@test.com", ["staff", "does_not_exist"]), Ct);

		result.Error.Should().Be(ServiceError.Invalid);
		db.Staff.Should().BeEmpty();
	}

	[Fact]
	public async Task RegisterAsync_SetsOrganizationId()
	{
		using var db = TestDbContextFactory.Create();

		var result = await CreateSut(db).RegisterAsync(Request("org@test.com", org: "org-123"), Ct);

		result.Value!.OrganizationId.Should().Be("org-123");
	}

	[Fact]
	public async Task LoginAsync_NonExistentUser_ReturnsNull()
	{
		using var db = TestDbContextFactory.Create();

		var result = await CreateSut(db).LoginAsync(new LoginRequest("nouser@test.com", "password123"), "127.0.0.1", Ct);

		result.Should().BeNull();
	}

	[Fact]
	public async Task LoginAsync_InactiveStaff_ReturnsNull()
	{
		using var db = TestDbContextFactory.Create();
		var sut = CreateSut(db);
		await sut.RegisterAsync(Request("inactive@test.com"), Ct);
		db.Staff.First(s => s.Email == "inactive@test.com").IsActive = false;
		await db.SaveChangesAsync(Ct);

		var result = await sut.LoginAsync(new LoginRequest("inactive@test.com", "password123"), "127.0.0.1", Ct);

		result.Should().BeNull();
	}
}
