namespace Cantera.Domain.Requests;

/// <summary>
/// V2-041. One fixed approver of one level, scoped to a unit or an organization. The chain of
/// V2-043 reads these rows; the scope is exactly one of the two, and the level repeats only across
/// different scopes.
/// </summary>
public sealed class RequestApprover
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid? OrganizationId { get; set; }

    public Guid? UnitId { get; set; }

    public short Level { get; set; }

    public Guid UserId { get; set; }

    public bool Active { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
}
