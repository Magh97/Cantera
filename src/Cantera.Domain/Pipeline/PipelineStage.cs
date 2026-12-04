namespace Cantera.Domain.Pipeline;

/// <summary>
/// PIP-01. What a stage is for, not just where it sits. The first six advance an application
/// through the search; <see cref="Rejected"/> and <see cref="Withdrawn"/> end it, and the
/// difference matters because one is a decision by the company and the other by the person.
/// </summary>
public enum StageKind
{
    Active,
    Rejected,
    Withdrawn,
}

/// <summary>
/// PIP-01. One column of the pipeline. The name and the position are configurable per tenant; the
/// key is the stable identifier a seeded stage and the API share, so renaming a column does not
/// orphan the applications standing in it.
/// </summary>
public sealed class PipelineStage
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public StageKind Kind { get; set; } = StageKind.Active;

    /// <summary>Unique per tenant: two columns cannot claim the same place in the order.</summary>
    public short Position { get; set; }

    /// <summary>PIP-04's business-day target, seeded at five until the SLA work reads it.</summary>
    public short SlaDays { get; set; } = 5;
}
