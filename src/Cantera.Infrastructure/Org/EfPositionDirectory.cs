using Cantera.Application.Abstractions;
using Cantera.Application.Org;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Cantera.Domain.Common;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Cantera.Infrastructure.Org;

/// <summary>
/// Positions, with the same cycle question as the units: the walk goes up the reporting line,
/// so a position whose new parent is one of its own descendants is refused before anything is
/// written and the line stays exactly as it was.
/// </summary>
public sealed class EfPositionDirectory(CanteraDbContext db, ICurrentTenant currentTenant) : IPositionDirectory
{
    private const string AncestorProbe = """
        with recursive ancestors as (
            select id, parent_position_id from position where id = @parent
            union all
            select position.id, position.parent_position_id
              from position
              join ancestors on position.id = ancestors.parent_position_id
        )
        select exists (select 1 from ancestors where id = @node)
        """;

    public async Task<IReadOnlyList<Position>> ListAsync(bool? active, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var query = db.Positions.AsNoTracking();

        if (active is { } wanted)
        {
            query = query.Where(position => position.Active == wanted);
        }

        var positions = await query.OrderBy(position => position.Code).ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return positions;
    }

    public async Task<Position?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var position = await db.Positions.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return position;
    }

    public async Task<bool> WouldCreateCycleAsync(Guid positionId, Guid parentId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var cycle = await EfUnitDirectory.AncestorProbeAsync(db, AncestorProbe, positionId, parentId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return cycle;
    }

    public async Task<Position> AddAsync(Position position, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.Positions.Add(position);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "That code is already used in this tenant.", field: "code");
        }

        await transaction.CommitAsync(cancellationToken);
        return position;
    }

    public async Task UpdateAsync(Position position, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.Positions.Update(position);
        await db.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An organization query runs inside a tenant; none is bound.");

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenantId, cancellationToken);

        return transaction;
    }
}




