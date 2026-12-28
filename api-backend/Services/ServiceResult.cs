namespace api_backend.Services;

/// <summary>Why a service operation failed; controllers map it to a ProblemDetails status (404 / 409 / 400).</summary>
public enum ServiceError
{
	NotFound,

	/// <summary>Clashes with existing state: slug or menu handle taken, another backup operation running.</summary>
	Conflict,

	Invalid,
}

/// <summary>
/// A service operation's value, or its <see cref="ServiceError"/> plus a user-facing <see cref="Detail"/>. Made with
/// <see cref="ServiceResult"/>: <c>return ServiceResult.NotFound;</c>, <c>return ServiceResult.Ok(value);</c>
/// </summary>
public record ServiceResult<T>(T? Value, ServiceError? Error = null, string? Detail = null)
{
	/// <summary>To pass a failure on as another result; null when it worked.</summary>
	public ServiceFailure? Failure => Error is { } error ? new(error, Detail) : null;

	public static implicit operator ServiceResult<T>(ServiceFailure failure) => new(default, failure.Error, failure.Detail);
}

/// <summary>A failed operation, whatever it would have returned: converts to every <see cref="ServiceResult{T}"/>.</summary>
public sealed record ServiceFailure(ServiceError Error, string? Detail = null);

public static class ServiceResult
{
	public static readonly ServiceFailure NotFound = new(ServiceError.NotFound);

	public static ServiceResult<T> Ok<T>(T value) => new(value);
	public static ServiceFailure Conflict(string? detail = null) => new(ServiceError.Conflict, detail);
	public static ServiceFailure Invalid(string detail) => new(ServiceError.Invalid, detail);
}
