namespace Cantera.Api.Errors;

/// <summary>
/// The one envelope API.md declares: code, message, an optional field and the correlation
/// id that also appears in the log line. Shared by the exception handler and the endpoint
/// guard so a refusal looks the same wherever it comes from.
/// </summary>
public sealed record ApiError(string Code, string Message, string? Field, string CorrelationId)
{
    public static ApiError Of(HttpContext context, string code, string message, string? field = null) =>
        new(code, message, field, context.TraceIdentifier);
}
