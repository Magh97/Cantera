using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Application.Notifications;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// V2-060. The finalist of an application, one per application. The write joins the trail and the
/// audit in the same transaction, so a state and its evidence cannot disagree.
/// </summary>
public sealed class EfFinalistDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IFinalistChecklistDirectory checklist,
    INotifier notifier,
    IClock clock,
    IProcessEventWriter? processEvents = null) : IFinalistDirectory
{
    public async Task<FinalistView?> GetAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await db.Finalists.AsNoTracking()
            .SingleOrDefaultAsync(finalist => finalist.ApplicationId == applicationId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return row is null ? null : ToView(row);
    }

    public async Task<FinalistView> ProposeAsync(
        Guid applicationId, Guid actorId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == application.CandidateId, cancellationToken);

        if (candidate is null || candidate.AnonymizedAt is not null)
        {
            throw new DomainException(ErrorCodes.Conflict, "An erased candidate cannot be a finalist.");
        }

        var finalist = new Finalist
        {
            TenantId = TenantId(),
            ApplicationId = applicationId,
            Status = FinalistStatus.Proposed,
            ProposedBy = actorId,
            ProposedAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Finalists.Add(finalist);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.Conflict, "The application already has a finalist.", field: "applicationId");
        }

        // V2-067. The requester is the one who confirms, so the proposal notice goes to them;
        // proposing one's own finalist does not send a notice to oneself.
        var requester = await (
            from row in db.Applications.AsNoTracking()
            join vacancy in db.Vacancies.AsNoTracking() on row.VacancyId equals vacancy.Id
            join request in db.HeadcountRequests.AsNoTracking() on vacancy.RequestId equals request.Id
            join user in db.UserAccounts.AsNoTracking() on request.RequesterId equals user.Id
            where row.Id == applicationId
            select new { user.Id, user.Email }).SingleOrDefaultAsync(cancellationToken);

        if (requester is not null && requester.Id != actorId)
        {
            await notifier.QueueAsync(
                [new RequestNotification(NotificationKeys.FinalistProposed, requester.Email, applicationId)],
                cancellationToken);
        }

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "finalist",
                entityId: finalist.Id,
                action: "finalist.proposed",
                organizationId: null,
                data: new { applicationId, status = "proposed" },
                cancellationToken);
        }

        await audit.WriteAsync(
            entity: "finalist",
            entityId: finalist.Id,
            action: "propose",
            before: null,
            after: new { applicationId, status = "proposed" },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(finalist);
    }

    public Task<FinalistView> ConfirmAsync(Guid id, Guid actorId, CancellationToken cancellationToken) =>
        TransitionAsync(id, finalist => finalist.Confirm(actorId, clock.UtcNow), "confirm", cancellationToken);

    public async Task<FinalistView> ValidateAsync(Guid id, Guid actorId, CancellationToken cancellationToken)
    {
        Guid applicationId;

        await using (var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken))
        {
            applicationId = await db.Finalists.AsNoTracking()
                .Where(finalist => finalist.Id == id)
                .Select(finalist => (Guid?)finalist.ApplicationId)
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new DomainException(ErrorCodes.NotFound, "The finalist does not exist.");

            await transaction.CommitAsync(cancellationToken);
        }

        var check = await checklist.GetAsync(applicationId, cancellationToken);

        if (!check.Ready)
        {
            var blocked = check.Items.Where(item => !item.Ready).Select(item => item.Name);
            throw new DomainException(
                ErrorCodes.RequestIncomplete,
                $"The finalist checklist is blocked: {string.Join("; ", blocked)}.",
                field: "checklist");
        }

        return await TransitionAsync(
            id,
            finalist => finalist.Validate(actorId, clock.UtcNow),
            "validate",
            cancellationToken,
            notify: (finalist, token) => NotifyCandidateAsync(
                finalist.ApplicationId, NotificationKeys.FinalistValidated, token));
    }

    /// <summary>
    /// V2-062. A rejection is not just a state: the application leaves the finalist stage and returns
    /// to the stage it came from, so the search keeps living without the person who did not pass.
    /// </summary>
    public async Task<FinalistView> RejectAsync(
        Guid id, string? reason, Guid actorId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var finalist = await db.Finalists
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The finalist does not exist.");

        var before = Finalist.WordOf(finalist.Status);
        finalist.Reject(actorId, reason, clock.UtcNow);

        var application = await db.Applications
            .SingleOrDefaultAsync(row => row.Id == finalist.ApplicationId, cancellationToken);

        var returnedTo = application is null
            ? null
            : await ReturnToPreviousStageAsync(application, actorId, finalist.RejectionReason!, cancellationToken);

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "finalist",
                entityId: finalist.Id,
                action: "finalist.rejected",
                organizationId: null,
                data: new { applicationId = finalist.ApplicationId, status = "rejected", returnedToStageId = returnedTo },
                cancellationToken);
        }

        await audit.WriteAsync(
            entity: "finalist",
            entityId: finalist.Id,
            action: "reject",
            before: new { status = before },
            after: new { status = Finalist.WordOf(finalist.Status), returnedToStageId = returnedTo },
            reason: finalist.RejectionReason,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(finalist);
    }

    /// <summary>
    /// V2-062. The application only walks back when it is still standing in Finalista; the stage it
    /// came from is the one the pipeline recorded, or the last active stage before Finalista.
    /// </summary>
    private async Task<Guid?> ReturnToPreviousStageAsync(
        CandidateApplication application, Guid actorId, string reason, CancellationToken cancellationToken)
    {
        var finalistStage = await db.PipelineStages.AsNoTracking()
            .SingleOrDefaultAsync(stage => stage.Key == "finalist", cancellationToken);

        if (finalistStage is null || application.CurrentStageId != finalistStage.Id)
        {
            return null;
        }

        var previous = application.PreviousStageId is { } previousId
            ? await db.PipelineStages.AsNoTracking()
                .SingleOrDefaultAsync(stage => stage.Id == previousId, cancellationToken)
            : null;

        if (previous is null || previous.Kind != StageKind.Active)
        {
            previous = await db.PipelineStages.AsNoTracking()
                .Where(stage => stage.Kind == StageKind.Active && stage.Position < finalistStage.Position)
                .OrderByDescending(stage => stage.Position)
                .FirstOrDefaultAsync(cancellationToken);
        }

        if (previous is null || previous.Id == application.CurrentStageId)
        {
            return null;
        }

        var at = clock.UtcNow;
        var from = application.CurrentStageId;
        application.MoveTo(previous.Id, at);

        db.StageTransitions.Add(new StageTransition
        {
            TenantId = TenantId(),
            ApplicationId = application.Id,
            FromStageId = from,
            ToStageId = previous.Id,
            ActorId = actorId,
            OccurredAt = at,
        });

        db.CandidateEvents.Add(new CandidateEvent
        {
            TenantId = TenantId(),
            CandidateId = application.CandidateId,
            Kind = "finalist_rejected",
            ActorId = actorId,
            Payload = new JsonObject
            {
                ["reason"] = reason,
                ["fromStageId"] = from.ToString("D"),
                ["toStageId"] = previous.Id.ToString("D"),
            },
        });

        return previous.Id;
    }

    private async Task<FinalistView> TransitionAsync(
        Guid id,
        Action<Finalist> change,
        string action,
        CancellationToken cancellationToken,
        string? reason = null,
        Func<Finalist, CancellationToken, Task>? notify = null)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var finalist = await db.Finalists
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The finalist does not exist.");

        var before = Finalist.WordOf(finalist.Status);
        change(finalist);

        if (notify is not null)
        {
            await notify(finalist, cancellationToken);
        }

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "finalist",
                entityId: finalist.Id,
                action: $"finalist.{action}",
                organizationId: null,
                data: new { applicationId = finalist.ApplicationId, status = Finalist.WordOf(finalist.Status) },
                cancellationToken);
        }

        await audit.WriteAsync(
            entity: "finalist",
            entityId: finalist.Id,
            action: action,
            before: new { status = before },
            after: new { status = Finalist.WordOf(finalist.Status) },
            reason: string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(finalist);
    }

    private async Task NotifyCandidateAsync(
        Guid applicationId, string template, CancellationToken cancellationToken)
    {
        var email = await (
            from application in db.Applications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            where application.Id == applicationId
            select candidate.Email).SingleOrDefaultAsync(cancellationToken);

        await notifier.QueueAsync(
            [new RequestNotification(template, email ?? string.Empty, applicationId)],
            cancellationToken);
    }

    private static FinalistView ToView(Finalist finalist) => new(
        finalist.Id,
        finalist.ApplicationId,
        Finalist.WordOf(finalist.Status),
        finalist.ProposedBy,
        finalist.ProposedAt,
        finalist.ConfirmedBy,
        finalist.ConfirmedAt,
        finalist.ValidatedBy,
        finalist.ValidatedAt,
        finalist.RejectedBy,
        finalist.RejectedAt,
        finalist.RejectionReason);

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A finalist is edited inside a tenant; none is bound.");
}
