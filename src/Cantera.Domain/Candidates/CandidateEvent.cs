using System.Text.Json.Nodes;

namespace Cantera.Domain.Candidates;

/// <summary>
/// CAN-08. One thing that happened to a candidate, in order. The kind names the event and the
/// payload carries what that kind needs — a previous stage, the survivor of a merge, the fields a
/// contact edit touched — so one table tells many stories without a column per story.
///
/// The actor is nullable because some events have no person behind them: an anonymisation runs on
/// request, and the timeline says so rather than inventing a user.
/// </summary>
public sealed class CandidateEvent
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid CandidateId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public JsonObject Payload { get; set; } = [];

    public Guid? ActorId { get; set; }

    public DateTimeOffset OccurredAt { get; private set; }
}
