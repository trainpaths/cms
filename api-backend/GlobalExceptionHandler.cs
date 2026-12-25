using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_backend;

public class GlobalExceptionHandler(
	IHostEnvironment env,
	ILogger<GlobalExceptionHandler> logger,
	IProblemDetailsService problemDetailsService) : IExceptionHandler
{
	public async ValueTask<bool> TryHandleAsync(
		HttpContext httpContext,
		Exception exception,
		CancellationToken cancellationToken)
	{
		var badText = IsUnstorableText(exception);
		if (badText)
			logger.LogWarning("Refused a request with a NUL character: {Path}", httpContext.Request.Path);
		else
			logger.LogError(exception, "Unhandled exception");

		var status = badText ? StatusCodes.Status400BadRequest : StatusCodes.Status500InternalServerError;
		var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

		var problem = new ProblemDetails
		{
			Status = status,
			Title = badText ? "The text contains characters that aren't allowed." : "An unexpected error occurred.",
			Instance = httpContext.Request.Path,
		};
		problem.Extensions["traceId"] = traceId;

		if (env.IsDevelopment() && !badText)
		{
			problem.Detail = exception.ToString();
		}

		httpContext.Response.StatusCode = status;

		return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
		{
			HttpContext = httpContext,
			ProblemDetails = problem,
		});
	}

	/// <summary>
	/// A NUL character in a string (first code) or in jsonb (second): valid JSON, so it gets past model validation, but
	/// Postgres can't store it. Handled here for every endpoint instead of on each field.
	/// </summary>
	private static bool IsUnstorableText(Exception exception) =>
		(exception is DbUpdateException ? exception.InnerException : exception) is PostgresException
		{
			SqlState: PostgresErrorCodes.CharacterNotInRepertoire or PostgresErrorCodes.UntranslatableCharacter,
		};
}
