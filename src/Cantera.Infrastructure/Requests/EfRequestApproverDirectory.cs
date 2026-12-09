using Cantera.Application.Abstractions;
using Cantera.Application.Requests;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Domain.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Requests;

/// <summary>
/// V2-043 and V2-045. The fixed approvers around one request and the catalogue that edits them: a
/// row belongs to a unit, an organization or the tenant, the account is active and holds the
/// Aprobador role, and a level repeats only across scopes.
/// </summary>
public sealed class EfRequestApproverDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IClock clock) : IRequestApproverDirectory, IRequestApproverAdminDirectory
{
    public async Task<IReadOnlyList<RequestApproverRow>> ListActiveAsync(
        Guid unitId,
        Guid? organizationId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rows = await db.RequestApprovers.AsNoTracking()
            .Where(row => row.Active
                && (row.UnitId == unitId
                    || (organizationId != null && row.OrganizationId == organizationId)
                    || (row.UnitId == null && row.OrganizationId == null)))
            .ToListAsync(cancellationToken);

        var userIds = rows.Select(row => row.UserId).Distinct().ToList();
        var users = await db.UserAccounts.AsNoTracking()
            .Where(user => userIds.Contains(user.Id) && user.Active)
            .ToDictionaryAsync(user => user.Id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return ToRows(rows, users);
    }

    /// <summary>
    /// NFR-1.1. All active fixed approvers, scopes included, so the list can resolve the chain
    /// of a whole page with one read. The caller applies the same scope precedence as
    /// <see cref="ListActiveAsync"/>.
    /// </summary>
    public async Task<IReadOnlyList<RequestApproverRow>> ListActiveAllAsync(
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rows = await db.RequestApprovers.AsNoTracking()
            .Where(row => row.Active)
            .ToListAsync(cancellationToken);

        var userIds = rows.Select(row => row.UserId).Distinct().ToList();
        var users = await db.UserAccounts.AsNoTracking()
            .Where(user => userIds.Contains(user.Id) && user.Active)
            .ToDictionaryAsync(user => user.Id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return ToRows(rows, users);
    }

    private static List<RequestApproverRow> ToRows(
        IReadOnlyList<RequestApprover> rows,
        Dictionary<Guid, UserAccount> users) =>
        rows
            .Where(row => users.ContainsKey(row.UserId))
            .Select(row => new RequestApproverRow(
                row.Id,
                row.OrganizationId,
                row.UnitId,
                row.Level,
                row.UserId,
                users[row.UserId].Email,
                users[row.UserId].FullName))
            .ToList();

    public async Task<IReadOnlyList<RequestApproverView>> ListAsync(
        Guid? unitId,
        Guid? organizationId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var query = db.RequestApprovers.AsNoTracking();

        if (unitId is { } unit)
        {
            query = query.Where(row => row.UnitId == unit);
        }

        if (organizationId is { } organization)
        {
            query = query.Where(row => row.OrganizationId == organization);
        }

        var rows = await query
            .OrderBy(row => row.Level)
            .ThenBy(row => row.CreatedAt)
            .ToListAsync(cancellationToken);

        var views = await ToViewsAsync(rows, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return views;
    }

    public async Task<IReadOnlyList<ApproverAccountRow>> ListAccountsAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rows = await (
            from user in db.UserAccounts.AsNoTracking()
            join userRole in db.UserRoles.AsNoTracking() on user.Id equals userRole.UserId
            join role in db.Roles.AsNoTracking() on userRole.RoleId equals role.Id
            where user.Active && role.Key == RoleKeys.Approver
            select new { user.Id, user.Email, user.FullName })
            .Distinct()
            .OrderBy(row => row.FullName)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return rows
            .Select(row => new ApproverAccountRow(row.Id, row.Email, row.FullName))
            .ToList();
    }

    public async Task<RequestApproverView> CreateAsync(
        RequestApproverCommand command,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var level = Level(command.Level);
        var userId = await RequireApproverAsync(command.UserId, cancellationToken);
        var organizationId = await ScopeAsync(command.UnitId, command.OrganizationId, cancellationToken);

        var row = new RequestApprover
        {
            TenantId = TenantId(),
            OrganizationId = organizationId.OrganizationId,
            UnitId = organizationId.UnitId,
            Level = level,
            UserId = userId,
            Active = command.Active ?? true,
            CreatedAt = clock.UtcNow,
        };

        db.RequestApprovers.Add(row);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That level already has an approver in this scope.",
                field: "level");
        }

        await audit.WriteAsync(
            entity: "request_approver",
            entityId: row.Id,
            action: "create",
            before: null,
            after: new { row.Level, row.UserId, row.OrganizationId, row.UnitId, row.Active },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return (await ReadAsync(row.Id, cancellationToken));
    }

    public async Task<RequestApproverView> UpdateAsync(
        Guid id,
        RequestApproverCommand command,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await db.RequestApprovers
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The fixed approver does not exist.");

        if (command.Level is not null)
        {
            row.Level = Level(command.Level);
        }

        if (command.UserId is not null)
        {
            row.UserId = await RequireApproverAsync(command.UserId, cancellationToken);
        }

        if (command.Active is { } active)
        {
            row.Active = active;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That level already has an approver in this scope.",
                field: "level");
        }

        await audit.WriteAsync(
            entity: "request_approver",
            entityId: row.Id,
            action: "update",
            before: null,
            after: new { row.Level, row.UserId, row.Active },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await ReadAsync(id, cancellationToken);
    }

    public async Task<RequestApproverView> DeactivateAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await db.RequestApprovers
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The fixed approver does not exist.");

        row.Active = false;

        await audit.WriteAsync(
            entity: "request_approver",
            entityId: row.Id,
            action: "deactivate",
            before: new { active = true },
            after: new { active = false },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await ReadAsync(id, cancellationToken);
    }

    private async Task<RequestApproverView> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await db.RequestApprovers.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The fixed approver does not exist.");

        var view = (await ToViewsAsync([row], cancellationToken)).Single();

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    private async Task<IReadOnlyList<RequestApproverView>> ToViewsAsync(
        List<RequestApprover> rows,
        CancellationToken cancellationToken)
    {
        var userIds = rows.Select(row => row.UserId).Distinct().ToList();
        var unitIds = rows.Where(row => row.UnitId is not null).Select(row => row.UnitId!.Value).Distinct().ToList();
        var organizationIds = rows
            .Where(row => row.OrganizationId is not null)
            .Select(row => row.OrganizationId!.Value)
            .Distinct()
            .ToList();

        var users = await db.UserAccounts.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, cancellationToken);
        var units = await db.OrgUnits.AsNoTracking()
            .Where(unit => unitIds.Contains(unit.Id))
            .ToDictionaryAsync(unit => unit.Id, unit => unit.Name, cancellationToken);
        var organizations = await db.Organizations.AsNoTracking()
            .Where(organization => organizationIds.Contains(organization.Id))
            .ToDictionaryAsync(organization => organization.Id, organization => organization.Name, cancellationToken);

        return rows
            .Select(row => new RequestApproverView(
                row.Id,
                row.OrganizationId,
                row.OrganizationId is { } organization ? organizations.GetValueOrDefault(organization) : null,
                row.UnitId,
                row.UnitId is { } unit ? units.GetValueOrDefault(unit) : null,
                row.Level,
                row.UserId,
                users.GetValueOrDefault(row.UserId)?.Email ?? string.Empty,
                users.GetValueOrDefault(row.UserId)?.FullName ?? string.Empty,
                row.Active,
                row.CreatedAt))
            .ToList();
    }

    private async Task<Guid> RequireApproverAsync(Guid? userId, CancellationToken cancellationToken)
    {
        if (userId is not { } id || id == Guid.Empty)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A fixed approver names its account.",
                field: "userId");
        }

        var active = await db.UserAccounts.AsNoTracking()
            .AnyAsync(user => user.Id == id && user.Active, cancellationToken);

        if (!active)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The account is not active in this tenant.",
                field: "userId");
        }

        var holdsRole = await (
            from userRole in db.UserRoles.AsNoTracking()
            join role in db.Roles.AsNoTracking() on userRole.RoleId equals role.Id
            where userRole.UserId == id && role.Key == RoleKeys.Approver
            select userRole.UserId).AnyAsync(cancellationToken);

        if (!holdsRole)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The account does not hold the Aprobador role.",
                field: "userId");
        }

        return id;
    }

    private async Task<(Guid? OrganizationId, Guid? UnitId)> ScopeAsync(
        Guid? unitId,
        Guid? organizationId,
        CancellationToken cancellationToken)
    {
        if (unitId is not null && organizationId is not null)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A fixed approver belongs to a unit, an organization or the tenant, not to two scopes.",
                field: "unitId");
        }

        if (unitId is { } unit)
        {
            var exists = await db.OrgUnits.AsNoTracking().AnyAsync(candidate => candidate.Id == unit, cancellationToken);

            if (!exists)
            {
                throw new DomainException(ErrorCodes.NotFound, "The unit does not exist.", field: "unitId");
            }
        }

        if (organizationId is { } organization)
        {
            var exists = await db.Organizations.AsNoTracking()
                .AnyAsync(candidate => candidate.Id == organization, cancellationToken);

            if (!exists)
            {
                throw new DomainException(ErrorCodes.NotFound, "The organization does not exist.", field: "organizationId");
            }
        }

        return (organizationId, unitId);
    }

    private static short Level(short? level)
    {
        if (level is not { } value || value is < 1 or > 10)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The level is between 1 and 10.",
                field: "level");
        }

        return value;
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("The fixed approvers are edited inside a tenant; none is bound.");
}
