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
/// Units, always inside the tenant the guard bound. The cycle question is answered by the
/// database with a recursive walk up the tree: asking "is the new parent a descendant of this
/// node" is the same as asking "does this node appear among the new parent's ancestors", and
/// the second one is one query instead of loading the subtree into memory.
/// </summary>
public sealed class EfUnitDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit) : IUnitDirectory
{
    private const string AncestorProbe = """
        with recursive ancestors as (
            select id, parent_id from org_unit where id = @parent
            union all
            select unit.id, unit.parent_id
              from org_unit unit
              join ancestors on unit.id = ancestors.parent_id
        )
        select exists (select 1 from ancestors where id = @node)
        """;

    public async Task<IReadOnlyList<OrgUnit>> ListAsync(bool? active, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var query = db.OrgUnits.AsNoTracking();

        if (active is { } wanted)
        {
            query = query.Where(unit => unit.Active == wanted);
        }

        var units = await query.OrderBy(unit => unit.Code).ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return units;
    }

    public async Task<OrgUnit?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var unit = await db.OrgUnits.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return unit;
    }

    public async Task<bool> WouldCreateCycleAsync(Guid unitId, Guid parentId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var cycle = await AncestorProbeAsync(db, AncestorProbe, unitId, parentId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return cycle;
    }

    public async Task<OrgUnit> AddAsync(OrgUnit unit, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.OrgUnits.Add(unit);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "That code is already used in this tenant.", field: "code");
        }

        await transaction.CommitAsync(cancellationToken);
        return unit;
    }

    public async Task UpdateAsync(OrgUnit unit, string? reason, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var before = await db.OrgUnits
            .AsNoTracking()
            .Where(candidate => candidate.Id == unit.Id)
            .Select(candidate => new
            {
                organizationId = candidate.OrganizationId,
                code = candidate.Code,
                name = candidate.Name,
                kind = candidate.Kind,
                managerEmployeeId = candidate.ManagerEmployeeId,
                parentId = candidate.ParentId,
                active = candidate.Active,
            })
            .SingleAsync(cancellationToken);

        db.OrgUnits.Update(unit);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "org_unit",
            entityId: unit.Id,
            action: "update",
            before,
            after: new
            {
                organizationId = unit.OrganizationId,
                code = unit.Code,
                name = unit.Name,
                kind = unit.Kind,
                managerEmployeeId = unit.ManagerEmployeeId,
                parentId = unit.ParentId,
                active = unit.Active,
            },
            reason,
            cancellationToken);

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

    internal static async Task<bool> AncestorProbeAsync(
        CanteraDbContext db, string sql, Guid nodeId, Guid parentId, CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();

        await using var command = connection.CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = sql;

        foreach (var (name, value) in new[] { ("node", nodeId), ("parent", parentId) })
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}




