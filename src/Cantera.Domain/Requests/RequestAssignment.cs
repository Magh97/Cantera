namespace Cantera.Domain.Requests;

/// <summary>
/// V2-007. One assignment of an approved request to a recruiter. A reassignment closes the active
/// row and writes a new one, so the history keeps who worked the request and why it moved.
/// </summary>
public sealed class RequestAssignment
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid RequestId { get; set; }

    public Guid RecruiterUserId { get; set; }

    public Guid AssignedBy { get; set; }

    public DateTimeOffset AssignedAt { get; set; }

    public DateTimeOffset? EndedAt { get; set; }

    public string? Reason { get; set; }

    public bool Active { get; set; } = true;
}
