using Cantera.Application.Abstractions;
using Cantera.Domain.Common;

namespace Cantera.Application.Pipeline;

public sealed record BulkRejectCommand(IReadOnlyList<Guid>? ApplicationIds, string? ReasonCode);

/// <summary>SCR-11. One row of the report: the application, whether it was rejected, and why not.</summary>
public sealed record BulkRejectRow(
    Guid ApplicationId,
    bool Rejected,
    string? Stage,
    string? ErrorCode,
    string? ErrorMessage);

public sealed record BulkRejectResult(int Rejected, int Failed, IReadOnlyList<BulkRejectRow> Rows);

/// <summary>
/// T-071 and SCR-11. Rejecting a selection uses one reason for every row and one transaction per
/// application: a row that fails is reported and the rest continue. A batch that rolled back the
/// successful rows because the third one was already rejected would be a batch nobody dares use.
/// </summary>
public sealed class BulkRejectHandler(
    IApplicationDecisionDirectory applications,
    IAuditContext auditContext)
{
    private const int MaxApplications = 100;

    public async Task<BulkRejectResult> HandleAsync(
        BulkRejectCommand command, CancellationToken cancellationToken)
    {
        var reason = (command.ReasonCode ?? string.Empty).Trim();

        if (reason.Length == 0)
        {
            throw new DomainException(
                ErrorCodes.RejectionReasonRequired,
                "A bulk rejection needs one reason code for the selection.",
                field: "reasonCode");
        }

        var ids = (command.ApplicationIds ?? []).Distinct().ToList();

        if (ids.Count == 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The selection is empty.", field: "applicationIds");
        }

        if (ids.Count > MaxApplications)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"A bulk rejection carries at most {MaxApplications} applications.",
                field: "applicationIds");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("A bulk rejection has an actor; the endpoint is not guarded.");

        var rows = new List<BulkRejectRow>(ids.Count);

        foreach (var id in ids)
        {
            try
            {
                var view = await applications.RejectAsync(id, reason, actorId, cancellationToken);
                rows.Add(new BulkRejectRow(id, true, view.Stage, null, null));
            }
            catch (DomainException refusal)
            {
                rows.Add(new BulkRejectRow(id, false, null, refusal.Code, refusal.Message));
            }
        }

        var rejected = rows.Count(row => row.Rejected);
        return new BulkRejectResult(rejected, rows.Count - rejected, rows);
    }
}
