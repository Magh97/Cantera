namespace Cantera.Domain.Tenancy;

/// <summary>
/// The organization the installation serves. Its own policy reads
/// <c>id = app.tenant_id</c>: a tenant row has no <c>tenant_id</c> column.
/// </summary>
public sealed class Tenant
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public string Slug { get; set; } = string.Empty;

    public string LegalName { get; set; } = string.Empty;

    public string? Rfc { get; set; }

    public string? Address { get; set; }

    public string? Phone { get; set; }

    public string Timezone { get; set; } = "America/Mexico_City";

    public string Currency { get; set; } = "MXN";

    public string? LogoKey { get; set; }

    public bool Active { get; set; } = true;

    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
}
