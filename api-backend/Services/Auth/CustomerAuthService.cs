using api_backend.Models.Auth;
using api_backend.Models.Auth.JWT;
using api_backend.Models.Dto;
using api_backend.Services.Auth.JWT;
using Microsoft.EntityFrameworkCore;

namespace api_backend.Services.Auth;

public class CustomerAuthService(
	AppDbContext db,
	PasswordHashService hasher,
	JwtTokenService tokens,
	RefreshTokenService refreshTokens)
	: PrincipalAuthService<Customer>(db, hasher, tokens, refreshTokens)
{
	protected override UserType Type => UserType.Customer;

	protected override UserInfo ToUserInfo(Customer customer) =>
		new(customer.Id, customer.Email, customer.DisplayName, AuthClaims.CustomerUserType, [], null, MustChangePassword: false,
			TwoFactorSetupRequired: false);

	protected override AccessToken CreateAccessToken(Customer customer, DateTimeOffset? twoFactorAt) =>
		Tokens.CreateAccessToken(customer.Id, customer.Email, AuthClaims.CustomerUserType, roles: []);

	public async Task<AuthResult?> LoginAsync(LoginRequest req, string? ip, CancellationToken ct = default)
	{
		var email = NormalizeEmail(req.Email);
		var customer = await Users.FirstOrDefaultAsync(c => c.Email == email, ct);
		if (customer is null || !customer.IsActive)
		{
			Hasher.VerifyDummy(req.Password);
			return null;
		}
		if (!VerifyPassword(customer, req.Password)) return null;

		customer.LastLoginAt = DateTimeOffset.UtcNow;
		return await IssueAsync(customer, ip, ct);
	}

	public async Task<AuthResult?> RegisterAsync(RegisterRequest req, string? ip, CancellationToken ct = default)
	{
		var email = NormalizeEmail(req.Email);
		if (await Db.Customers.AnyAsync(c => c.Email == email, ct))
			return null;

		var customer = new Customer
		{
			Email = email,
			PasswordHash = Hasher.Hash(req.Password),
			DisplayName = req.DisplayName,
		};
		Db.Customers.Add(customer);

		try
		{
			return await IssueAsync(customer, ip, ct);
		}
		catch (DbUpdateException ex) when (ex.IsUniqueViolation())
		{
			return null; // concurrent registration of the same email
		}
	}
}
