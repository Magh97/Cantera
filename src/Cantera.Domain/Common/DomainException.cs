namespace Cantera.Domain.Common;

/// <summary>
/// A rule refused the operation. The code is the contract (it appears in the API
/// envelope); the message is for a human reading a log, never for a user deciding
/// what to do. HTTP status is derived from the code family, not chosen at the throw.
/// </summary>
public sealed class DomainException(string code, string message, string? field = null, int? retryAfterSeconds = null) : Exception(message)
{
    public string Code { get; } = code;

    public string? Field { get; } = field;

    /// <summary>
    /// Seconds until the operation can be retried, when the refusal is temporary. It leaves
    /// as <c>Retry-After</c> so the client can name the exact minute without a second contract.
    /// </summary>
    public int? RetryAfterSeconds { get; } = retryAfterSeconds;
}
