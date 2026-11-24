namespace Cantera.Domain.Audit;

/// <summary>
/// One append-only entry. Written inside the transaction that performs the change,
/// so a failed audit write rolls the change back. The database rejects UPDATE and
/// DELETE from T-016; the table is here from the first migration so no history
/// starts late.
/// </summary>
public sealed class AuditEntry
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid? ActorId { get; set; }

    public string? ActorRole { get; set; }

    public string Entity { get; set; } = string.Empty;

    public Guid? EntityId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string? Before { get; set; }

    public string? After { get; set; }

    public string? Reason { get; set; }

    public System.Net.IPAddress? Ip { get; set; }

    public Guid CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; private set; } = DateTimeOffset.UtcNow;
}
