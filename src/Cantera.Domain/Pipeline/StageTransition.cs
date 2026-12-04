namespace Cantera.Domain.Pipeline;

/// <summary>
/// PIP-07. A reason a recruiter may reject with. The key is what a transition stores and a report
/// groups by; the name is what the screen shows and a tenant may edit.
/// </summary>
public sealed class RejectionReason
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool Active { get; set; } = true;

    public bool Builtin { get; set; }
}

/// <summary>
/// PIP-02 and SCR-09. One move of one application: where it came from, where it went, who moved it,
/// when, and the reason when the move is a rejection. The row is the audit of the pipeline.
/// </summary>
public sealed class StageTransition
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    public Guid? FromStageId { get; set; }

    public Guid ToStageId { get; set; }

    public Guid ActorId { get; set; }

    public string? ReasonCode { get; set; }

    public DateTimeOffset OccurredAt { get; set; }
}
