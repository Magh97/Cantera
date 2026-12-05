using Cantera.Application.Abstractions;
using Cantera.Application.Pipeline;
using Cantera.Domain.Common;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Pipeline;

/// <summary>
/// T-110 and PIP-04. Reordering moves every position through a temporary range before assigning the
/// final one: the unique index would otherwise refuse the second update of a swap.
/// </summary>
public sealed class EfStageDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : IStageDirectory
{
    public async Task<IReadOnlyList<PipelineStageView>> ListAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var stages = await db.PipelineStages.AsNoTracking()
            .OrderBy(stage => stage.Position)
            .Select(stage => new PipelineStageView(
                stage.Id,
                stage.Key,
                stage.Name,
                KindWord(stage.Kind),
                stage.Position,
                stage.SlaDays))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return stages;
    }

    public async Task<PipelineStageView> UpdateAsync(
        Guid id, StagePatch patch, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var stages = await db.PipelineStages
            .OrderBy(stage => stage.Position)
            .ToListAsync(cancellationToken);

        var target = stages.SingleOrDefault(stage => stage.Id == id)
            ?? throw new DomainException(ErrorCodes.NotFound, "The stage does not exist.");

        if (patch.Name is { } name)
        {
            target.Name = name;
        }

        if (patch.SlaDays is { } sla)
        {
            target.SlaDays = sla;
        }

        if (patch.Position is { } position && position != target.Position)
        {
            if (position > stages.Count)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    $"The position is one of {stages.Count}.",
                    field: "position");
            }

            stages.Remove(target);
            stages.Insert(position - 1, target);

            for (var index = 0; index < stages.Count; index++)
            {
                stages[index].Position = (short)(1000 + index);
            }

            await db.SaveChangesAsync(cancellationToken);

            for (var index = 0; index < stages.Count; index++)
            {
                stages[index].Position = (short)(index + 1);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new PipelineStageView(
            target.Id,
            target.Key,
            target.Name,
            KindWord(target.Kind),
            target.Position,
            target.SlaDays);
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A stage lives inside a tenant; none is bound.");

    private static string KindWord(StageKind kind) => kind switch
    {
        StageKind.Active => "active",
        StageKind.Rejected => "rejected",
        _ => "withdrawn",
    };
}
