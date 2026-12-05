namespace Cantera.Domain.Org;

/// <summary>V2. The two business entities one installation can serve.</summary>
public static class OrganizationKinds
{
    public const string Internal = "internal";

    public const string Client = "client";
}

/// <summary>
/// V2-001. The business entity that owns vacancies and people. A corporate installation has
/// one internal organization; an agency has one internal organization plus one per client.
/// The tenant remains the installation boundary; the organization scopes the work inside it.
/// </summary>
public sealed class Organization
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    /// <summary>The stable key the import and the URLs use, unique inside the tenant.</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string LegalName { get; set; } = string.Empty;

    public string? Rfc { get; set; }

    public string Kind { get; set; } = OrganizationKinds.Internal;

    /// <summary>A group can nest one legal entity under another; a client usually has no parent.</summary>
    public Guid? ParentOrganizationId { get; set; }

    public bool Active { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
}
