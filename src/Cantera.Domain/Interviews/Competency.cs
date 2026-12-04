namespace Cantera.Domain.Interviews;

/// <summary>
/// ITV-04. One of the five things an interviewer scores, with the weight that turns the five notes
/// into one number. The weights are seeded per tenant and must sum to 1; a weight changed here
/// changes the next scorecard, not the ones already stored.
/// </summary>
public sealed class Competency
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Between 0 and 1; the five of a tenant sum to 1.</summary>
    public decimal Weight { get; set; }

    public short Position { get; set; }

    public bool Active { get; set; } = true;
}
