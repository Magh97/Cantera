namespace Cantera.Domain.Tenancy;

/// <summary>
/// TEN-07. One hostname that resolves to a tenant. The unique host is what lets a hosted
/// deployment serve acme.example and reclutamiento.globex.mx from the same process; a tenant
/// without a row still answers on its subdomain of the configured base domain.
/// </summary>
public sealed class TenantHost
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Host { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}
