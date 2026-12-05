namespace Cantera.Domain.Tenancy;

/// <summary>
/// IAM-08. One trip to the directory: the state guards the callback, the verifier and nonce belong
/// to this attempt, and the ticket is the one-time hand-off that turns a browser redirect into a
/// session without putting a token in a URL.
/// </summary>
public sealed class OidcLogin
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string CodeVerifier { get; set; } = string.Empty;

    public string Nonce { get; set; } = string.Empty;

    /// <summary>The callback URL the provider must return to; the exchange reuses it exactly.</summary>
    public string RedirectUri { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Set when the provider returned and the account was found; the state is then spent.</summary>
    public DateTimeOffset? CallbackAt { get; set; }

    public Guid? UserId { get; set; }

    public string? Ticket { get; set; }

    public DateTimeOffset? ConsumedAt { get; set; }
}
