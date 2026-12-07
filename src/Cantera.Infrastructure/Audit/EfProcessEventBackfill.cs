using Cantera.Application.Abstractions;
using Cantera.Application.Audit;
using Cantera.Domain.Audit;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Audit;

/// <summary>V2-097. The backfill reads the source rows and only adds the events that are missing.</summary>
public sealed class EfProcessEventBackfill(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : IProcessEventBackfill
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("The backfill runs inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var existing = await db.ProcessEvents.AsNoTracking()
            .Select(row => new { row.Entity, row.EntityId, row.Action, row.OccurredAt })
            .ToListAsync(cancellationToken);

        var seen = existing
            .Select(row => (row.Entity, row.EntityId, row.Action, row.OccurredAt))
            .ToHashSet();

        var added = 0;

        var transitions = await (
            from transition in db.StageTransitions.AsNoTracking()
            join toStage in db.PipelineStages.AsNoTracking() on transition.ToStageId equals toStage.Id
            join fromStage in db.PipelineStages.AsNoTracking() on transition.FromStageId equals fromStage.Id
            select new
            {
                transition.ApplicationId,
                transition.ActorId,
                transition.OccurredAt,
                FromId = fromStage.Id,
                FromName = fromStage.Name,
                ToId = toStage.Id,
                ToName = toStage.Name,
                ToKind = toStage.Kind,
                transition.ReasonCode,
            }).ToListAsync(cancellationToken);

        foreach (var transition in transitions)
        {
            var action = transition.ToKind == StageKind.Rejected
                ? "application.rejected"
                : "stage.moved";

            if (!seen.Add(("application", transition.ApplicationId, action, transition.OccurredAt)))
            {
                continue;
            }

            db.ProcessEvents.Add(ProcessEvent.Create(
                tenantId,
                null,
                "application",
                transition.ApplicationId,
                action,
                transition.ActorId,
                null,
                new
                {
                    fromStageId = transition.FromId,
                    toStageId = transition.ToId,
                    from = transition.FromName,
                    to = transition.ToName,
                    reasonCode = transition.ReasonCode,
                },
                Guid.Empty,
                transition.OccurredAt));

            added++;
        }

        var contracts = await db.Contracts.AsNoTracking().ToListAsync(cancellationToken);

        foreach (var contract in contracts)
        {
            if (!seen.Add(("application", contract.ApplicationId, "contract.registered", contract.RegisteredAt)))
            {
                continue;
            }

            db.ProcessEvents.Add(ProcessEvent.Create(
                tenantId,
                null,
                "application",
                contract.ApplicationId,
                "contract.registered",
                contract.RegisteredBy,
                null,
                new { contractId = contract.Id, contractType = contract.ContractType.ToString() },
                Guid.Empty,
                contract.RegisteredAt));

            added++;
        }

        var finalists = await db.Finalists.AsNoTracking().ToListAsync(cancellationToken);

        foreach (var finalist in finalists)
        {
            Add(tenantId, finalist, "finalist.proposed", finalist.ProposedAt, finalist.ProposedBy, seen, ref added);

            if (finalist.ValidatedAt is { } validatedAt)
            {
                Add(tenantId, finalist, "finalist.validated", validatedAt, finalist.ValidatedBy ?? finalist.ProposedBy, seen, ref added);
            }

            if (finalist.RejectedAt is { } rejectedAt)
            {
                Add(tenantId, finalist, "finalist.rejected", rejectedAt, finalist.RejectedBy ?? finalist.ProposedBy, seen, ref added);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return added;
    }

    private void Add(
        Guid tenantId,
        Domain.Candidates.Finalist finalist,
        string action,
        DateTimeOffset occurredAt,
        Guid actorId,
        HashSet<(string, Guid, string, DateTimeOffset)> seen,
        ref int added)
    {
        if (!seen.Add(("finalist", finalist.Id, action, occurredAt)))
        {
            return;
        }

        db.ProcessEvents.Add(ProcessEvent.Create(
            tenantId,
            null,
            "finalist",
            finalist.Id,
            action,
            actorId,
            null,
            new { applicationId = finalist.ApplicationId },
            Guid.Empty,
            occurredAt));

        added++;
    }
}
