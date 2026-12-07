using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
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
    IClock clock,
    INotifier notifier,
    IProcessEventWriter? processEvents = null) : IApplicationDecisionDirectory
{
    public async Task<ApplicationDecisionView> MoveAsync(
        Guid applicationId, Guid toStageId, string? reasonCode, Guid actorId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A stage move happens inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var application = await db.Applications
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var from = await db.PipelineStages.AsNoTracking()
            .SingleOrDefaultAsync(stage => stage.Id == application.CurrentStageId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.Conflict, "The current stage no longer exists.");

        var to = await db.PipelineStages.AsNoTracking()
            .SingleOrDefaultAsync(stage => stage.Id == toStageId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The destination stage does not exist.", field: "toStageId");

        if (!PipelineTransitions.CanMove(from.Key, to.Key))
        {
            var allowed = PipelineTransitions.AllowedFrom(from.Key);
            var names = await db.PipelineStages.AsNoTracking()
                .Where(stage => allowed.Contains(stage.Key))
                .OrderBy(stage => stage.Position)
                .Select(stage => stage.Name)
                .ToListAsync(cancellationToken);

            throw new DomainException(
                ErrorCodes.StageTransitionInvalid,
                $"A move from '{from.Name}' to '{to.Name}' is not declared. Allowed destinations: {string.Join(", ", names)}.",
                field: "toStageId");
        }

        // V2-059. A required interview without a result holds the application where it is; a
        // rejected destination is the way out, so it does not ask for the pending stages.
        if (to.Kind != Cantera.Domain.Pipeline.StageKind.Rejected)
        {
            var pendingInterviews = await (
                from interview in db.Interviews.AsNoTracking()
                join stage in db.InterviewStages.AsNoTracking() on interview.StageId equals stage.Id into stages
                from stage in stages.DefaultIfEmpty()
                where interview.ApplicationId == applicationId
                    && interview.Status == Cantera.Domain.Interviews.InterviewStatus.Scheduled
                    && (stage == null || stage.Required)
                select interview.ScheduledAt).ToListAsync(cancellationToken);

            if (pendingInterviews.Count > 0)
            {
                throw new DomainException(
                    ErrorCodes.StageTransitionInvalid,
                    $"The application has {pendingInterviews.Count} pending interview stage(s); record their result first.",
                    field: "toStageId");
            }
        }

        string? code = null;

        if (!string.IsNullOrWhiteSpace(reasonCode) || to.Kind == StageKind.Rejected)
        {
            var key = (reasonCode ?? string.Empty).Trim();

            if (key.Length == 0)
            {
                throw new DomainException(
                    ErrorCodes.RejectionReasonRequired,
                    "Moving to Rechazado needs a reason code.",
                    field: "reasonCode");
            }

            var reason = await db.RejectionReasons.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Key == key && candidate.Active, cancellationToken)
                ?? throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    $"'{key}' is not an active rejection reason.",
                    field: "reasonCode");

            code = reason.Key;
        }

        var at = clock.UtcNow;
        var fromStageId = application.CurrentStageId;

        application.MoveTo(to.Id, at, close: to.Kind != StageKind.Active);

        db.StageTransitions.Add(new StageTransition
        {
            TenantId = tenantId,
            ApplicationId = application.Id,
            FromStageId = fromStageId,
            ToStageId = to.Id,
            ActorId = actorId,
            ReasonCode = code,
            OccurredAt = at,
        });

        db.CandidateEvents.Add(new CandidateEvent
        {
            TenantId = tenantId,
            CandidateId = application.CandidateId,
            Kind = "stage_moved",
            ActorId = actorId,
            Payload = new JsonObject
            {
                ["fromStageId"] = fromStageId.ToString("D"),
                ["toStageId"] = to.Id.ToString("D"),
                ["reasonCode"] = code,
            },
        });

        if (to.Kind == StageKind.Rejected)
        {
            await QueueRejectionAsync(application, from.Key, cancellationToken);
        }

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "application",
                entityId: application.Id,
                action: to.Kind == StageKind.Rejected ? "application.rejected" : "stage.moved",
                organizationId: null,
                data: new
                {
                    fromStageId = fromStageId,
                    toStageId = to.Id,
                    from = from.Name,
                    to = to.Name,
                    reasonCode = code,
                },
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ApplicationDecisionView(application.Id, to.Id, to.Name, code, at);
    }

    private async Task QueueRejectionAsync(
        CandidateApplication application, string fromStageKey, CancellationToken cancellationToken)
    {
        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == application.CandidateId, cancellationToken);

        if (candidate is null)
        {
            return;
        }

        await notifier.QueueAsync(
            [new RequestNotification(NotificationKeys.RejectionFor(fromStageKey), candidate.Email, application.Id)],
            cancellationToken);
    }

    public async Task<ReopenApplicationResult> ReopenAsync(
        Guid applicationId, string reason, Guid actorId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A reopen happens inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var application = await db.Applications
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var current = await db.PipelineStages.AsNoTracking()
            .SingleOrDefaultAsync(stage => stage.Id == application.CurrentStageId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.Conflict, "The current stage no longer exists.");

        if (current.Kind != StageKind.Rejected)
        {
            throw new DomainException(
                ErrorCodes.Conflict, "Only a rejected application can be reopened.", field: "status");
        }

        if (application.PreviousStageId is not { } previousId)
        {
            throw new DomainException(ErrorCodes.Conflict, "The application has no previous stage.");
        }

        var previous = await db.PipelineStages.AsNoTracking()
            .SingleOrDefaultAsync(stage => stage.Id == previousId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.Conflict, "The previous stage no longer exists.");

        if (previous.Kind != StageKind.Active)
        {
            throw new DomainException(
                ErrorCodes.Conflict, "The application cannot return to a stage that is not active.");
        }

        var at = clock.UtcNow;
        application.Reopen(previous.Id, at);

        db.StageTransitions.Add(new StageTransition
        {
            TenantId = tenantId,
            ApplicationId = application.Id,
            FromStageId = current.Id,
            ToStageId = previous.Id,
            ActorId = actorId,
            OccurredAt = at,
        });

        db.CandidateEvents.Add(new CandidateEvent
        {
            TenantId = tenantId,
            CandidateId = application.CandidateId,
            Kind = "reopened",
            ActorId = actorId,
            Payload = new JsonObject
            {
                ["reason"] = reason,
                ["fromStageId"] = current.Id.ToString("D"),
                ["toStageId"] = previous.Id.ToString("D"),
            },
        });

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "application",
                entityId: application.Id,
                action: "application.reopened",
                organizationId: null,
                data: new { fromStageId = current.Id, toStageId = previous.Id, reason },
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ReopenApplicationResult(application.Id, previous.Id, previous.Name, reason, at);
    }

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
        var fromStage = await db.PipelineStages.AsNoTracking()
            .SingleOrDefaultAsync(stage => stage.Id == from, cancellationToken);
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

        if (fromStage is not null)
        {
            await QueueRejectionAsync(application, fromStage.Key, cancellationToken);
        }

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "application",
                entityId: application.Id,
                action: "application.rejected",
                organizationId: null,
                data: new
                {
                    fromStageId = from,
                    toStageId = rejectedStage.Id,
                    from = fromStage?.Name,
                    to = rejectedStage.Name,
                    reasonCode = reason.Key,
                },
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ApplicationDecisionView(
            application.Id, rejectedStage.Id, rejectedStage.Name, reason.Key, at);
    }
}
