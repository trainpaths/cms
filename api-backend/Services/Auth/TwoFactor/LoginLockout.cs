namespace api_backend.Services.Auth.TwoFactor;

/// <summary>
/// Pause after wrong tries in a row: 1 minute at the 5th, doubling with every further one up to 15. Passwords and codes
/// count separately (<see cref="Models.Auth.Staff"/>).
/// </summary>
public static class LoginLockout
{
	public const int Tries = 5;
	private const int MaxMinutes = 15;

	public static DateTimeOffset? Until(int failures, DateTimeOffset now) => failures < Tries
		? null
		: now.AddMinutes(Math.Min(MaxMinutes, 1 << Math.Min(failures - Tries, 4)));
}
