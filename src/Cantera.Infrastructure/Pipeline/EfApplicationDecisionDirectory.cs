using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;
using Cantera.Application.Pipeline;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Pipeline;

/// <summary>
/// SCR-09 and PIP-07. A rejection finds the terminal stage by kind, checks the reason against the
/// tenant's seeded list, moves the application, and writes both the transition and the candidate
/// event in the same transaction. A reason code that does not exist changes nothing.
/// </summary>
public sealed class EfApplicationDecisionDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IClock clock) : IApplicationDecisionDirectory
{
    public async Task<ApplicationDecisionView> RejectAsync(
        Guid applicationId, string reasonCode, Guid actorId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A rejection happens inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var application = await db.Applications
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var rejectedStage = await db.PipelineStages.AsNoTracking()
            .Where(stage => stage.Kind == StageKind.Rejected)
            .OrderBy(stage => stage.Position)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.Conflict, "The tenant has no rejected stage. Run the catalogue seed.");

        var reason = await db.RejectionReasons.AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.Key == reasonCode && candidate.Active, cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"'{reasonCode}' is not an active rejection reason.",
                field: "reasonCode");

        var from = application.CurrentStageId;
        var at = clock.UtcNow;

        application.MoveTo(rejectedStage.Id, at, close: true);

        db.StageTransitions.Add(new StageTransition
        {
            TenantId = tenantId,
            ApplicationId = application.Id,
            FromStageId = from,
            ToStageId = rejectedStage.Id,
            ActorId = actorId,
            ReasonCode = reason.Key,
            OccurredAt = at,
        });

        db.CandidateEvents.Add(new CandidateEvent
        {
            TenantId = tenantId,
            CandidateId = application.CandidateId,
            Kind = "rejected",
            ActorId = actorId,
            Payload = new JsonObject
            {
                ["fromStageId"] = from.ToString("D"),
                ["toStageId"] = rejectedStage.Id.ToString("D"),
                ["reasonCode"] = reason.Key,
            },
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ApplicationDecisionView(
            application.Id, rejectedStage.Id, rejectedStage.Name, reason.Key, at);
    }
}
