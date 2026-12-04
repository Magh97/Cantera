using Cantera.Application.Abstractions;
using Cantera.Domain.Common;

namespace Cantera.Application.Pipeline;

/// <summary>SCR-09. The application's new stage after a rejection, with the reason and the instant.</summary>
public sealed record ApplicationDecisionView(
    Guid ApplicationId,
    Guid StageId,
    string Stage,
    string? ReasonCode,
    DateTimeOffset OccurredAt);

/// <summary>
/// SCR-09 and PIP-07. A rejection requires a reason from the tenant's seeded list, writes the
/// transition and the candidate event, and moves the application to the terminal stage.
/// </summary>
public interface IApplicationDecisionDirectory
{
    Task<ApplicationDecisionView> RejectAsync(
        Guid applicationId, string reasonCode, Guid actorId, CancellationToken cancellationToken);

    Task<ApplicationDecisionView> MoveAsync(
        Guid applicationId, Guid toStageId, string? reasonCode, Guid actorId, CancellationToken cancellationToken);
}

public sealed class RejectApplicationHandler(
    IApplicationDecisionDirectory applications,
    IAuditContext auditContext)
{
    public Task<ApplicationDecisionView> HandleAsync(
        Guid applicationId, string? reasonCode, CancellationToken cancellationToken)
    {
        var trimmed = (reasonCode ?? string.Empty).Trim();

        if (trimmed.Length == 0)
        {
            throw new DomainException(
                ErrorCodes.RejectionReasonRequired,
                "Rejecting an application needs a reason code.",
                field: "reasonCode");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("A rejection has an actor; the endpoint is not guarded.");

        return applications.RejectAsync(applicationId, trimmed, actorId, cancellationToken);
    }
}

/// <summary>PIP-02. A move names its destination; the declaration decides whether that destination is allowed.</summary>
public sealed class MoveApplicationHandler(
    IApplicationDecisionDirectory applications,
    IAuditContext auditContext)
{
    public Task<ApplicationDecisionView> HandleAsync(
        Guid applicationId, Guid toStageId, string? reasonCode, CancellationToken cancellationToken)
    {
        if (toStageId == Guid.Empty)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The destination stage is required.", field: "toStageId");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("A move has an actor; the endpoint is not guarded.");

        return applications.MoveAsync(
            applicationId,
            toStageId,
            string.IsNullOrWhiteSpace(reasonCode) ? null : reasonCode.Trim(),
            actorId,
            cancellationToken);
    }
}