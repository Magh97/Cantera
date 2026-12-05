namespace Cantera.Application.Tenancy;

/// <summary>TEN-07. What a host resolves to: the installation tenant and the slug it signs in with.</summary>
public sealed record TenantIdentity(Guid Id, string Slug);

/// <summary>
/// The hostname the request arrived on. The web host implements it; the resolver never sees
/// <c>HttpContext</c>, which keeps the resolution rule testable without a server.
/// </summary>
public interface ITenantContext
{
    string? Host { get; }
}

/// <summary>
/// TEN-07. Host to tenant, before a session exists: an explicit host row, a subdomain of the
/// configured base domain, or the on-premise <c>Tenant:Slug</c> when no base domain is set.
/// </summary>
public interface ITenantResolver
{
    Task<TenantIdentity?> ResolveAsync(string? host, CancellationToken cancellationToken);
}
