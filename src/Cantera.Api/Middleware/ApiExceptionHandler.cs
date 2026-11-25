using Cantera.Application.Errors;
using Cantera.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;

namespace Cantera.Api.Middleware;

/// <summary>
/// Turns a refusal into the one envelope the contract declares: code, message, an
/// optional field and the correlation id that also appears in the log line. No stack
/// trace, and the status is never chosen at the call site.
/// </summary>
internal sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    private sealed record ErrorResponse(string Code, string Message, string? Field, string CorrelationId);

    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DomainException refusal)
        {
            return false;
        }

        var correlationId = context.TraceIdentifier;
        var status = ErrorCatalog.StatusFor(refusal.Code);

        logger.LogWarning(
            "Refused {Code} on {Method} {Path} [{CorrelationId}]: {Message}",
            refusal.Code, context.Request.Method, context.Request.Path, correlationId, refusal.Message);

        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(
            new ErrorResponse(refusal.Code, refusal.Message, refusal.Field, correlationId),
            cancellationToken);

        return true;
    }
}
