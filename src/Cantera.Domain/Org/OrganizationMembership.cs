using Cantera.Domain.Iam;

namespace Cantera.Domain.Org;

/// <summary>
/// V2-002. One row per role a user holds inside an organization. A user can belong to several
/// organizations (an agency recruiter), and can hold more than one role in the same one; a client
/// user normally has one. The membership is the scope, not a second tenant.
/// </summary>
public sealed class OrganizationMembership
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid OrganizationId { get; set; }

    public Guid UserId { get; set; }

    public Guid RoleId { get; set; }

    public bool Active { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
}
