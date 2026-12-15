using Cantera.Api.Errors;
using Cantera.Api.Security;
using Cantera.Application.Errors;
using Cantera.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Api.Middleware;

/// <summary>
/// Turns a refusal into the one envelope the contract declares: code, message, an
/// optional field and the correlation id that also appears in the log line. No stack
/// trace, and the status is never chosen at the call site.
/// </summary>
internal sealed class ApiExceptionHandler(
    ILogger<ApiExceptionHandler> logger,
    IWebHostEnvironment environment) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        // A body that is not JSON is a client mistake with a contract answer, not a 500.
        // Leaving it as 500 would fill the error log with requests that never reached a rule.
        var refusal = exception switch
        {
            DomainException domain => domain,
            BadHttpRequestException => new DomainException(
                ErrorCodes.ValidationFailed, "The request body is not valid JSON.", field: "body"),
            // A unique violation the use case did not translate is a concurrent write, not a 500:
            // the caller can refresh and retry, and the correlation id still names the failure.
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
                new DomainException(
                    ErrorCodes.Conflict,
                    "The record was changed concurrently; refresh and try again."),
            // S-11. A saturated pool or a transient database failure is a temporary refusal the
            // caller can retry, not a 500 with a stack trace in the log.
            PostgresException { SqlState: "53300" } => DatabaseUnavailable(),
            DbUpdateException { InnerException: PostgresException { SqlState: "53300" } } => DatabaseUnavailable(),
            NpgsqlException { IsTransient: true } => DatabaseUnavailable(),
            _ => null,
        };

        if (refusal is null)
        {
            return false;
        }

        var correlationId = context.TraceIdentifier;
        var status = ErrorCatalog.StatusFor(refusal.Code);

        if (refusal.RetryAfterSeconds is { } seconds)
        {
            context.Response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        logger.LogWarning(
            "Refused {Code} on {Method} {Path} [{CorrelationId}]: {Message}",
            refusal.Code, context.Request.Method, context.Request.Path, correlationId, refusal.Message);

        // The exception handler clears the response before writing; the perimeter is applied again
        // so the refusal carries the same headers as a successful answer.
        SecurityHeaders.Apply(context, environment.IsDevelopment());

        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(
            ApiError.Of(context, refusal.Code, refusal.Message, refusal.Field),
            cancellationToken);

        return true;
    }

    private static DomainException DatabaseUnavailable() =>
        new(
            ErrorCodes.DatabaseUnavailable,
            "The database is temporarily unavailable; retry shortly.",
            retryAfterSeconds: 5);
}
