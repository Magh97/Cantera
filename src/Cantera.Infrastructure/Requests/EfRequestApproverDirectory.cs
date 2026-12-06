using Cantera.Application.Abstractions;
using Cantera.Application.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Requests;

/// <summary>
/// V2-043. The active approvers around one request: its unit, its organization and the tenant
/// default. The resolver decides which scope wins; this read returns all three so it can compare.
/// </summary>
public sealed class EfRequestApproverDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : IRequestApproverDirectory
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

        return rows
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
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("The approvers of a request are read inside a tenant; none is bound.");
}
