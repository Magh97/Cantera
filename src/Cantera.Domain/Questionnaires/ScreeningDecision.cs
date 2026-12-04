using System.Text.Json.Nodes;
using Cantera.Domain.Pipeline;

namespace Cantera.Domain.Questionnaires;

/// <summary>
/// SCR-06 and SCR-09. One screening pass over one application: the answers as they were given, the
/// result, the reason when there is one, and who decided it. Re-capturing appends a new decision,
/// so the previous one stays readable against the version it was taken with.
/// </summary>
public sealed class ScreeningDecision
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    public ScreeningResult Result { get; set; } = ScreeningResult.Unknown;

    /// <summary>The answers, as a JSON array of { code, value } objects.</summary>
    public JsonArray Answers { get; set; } = [];

    public string? Summary { get; set; }

    public string? ReasonCode { get; set; }

    public Guid DecidedBy { get; set; }

    public DateTimeOffset DecidedAt { get; private set; }
}
