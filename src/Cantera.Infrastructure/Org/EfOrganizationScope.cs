using Cantera.Application.Abstractions;
using Cantera.Application.Org.Organizations;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Org;

/// <summary>
/// V2-002. The membership table is the scope. The query runs inside the tenant transaction, so
/// the tenant policy and the membership filter compose: a user of one organization never sees
/// the rows of another, and an administrator sees only its own tenant.
/// </summary>
public sealed class EfOrganizationScope(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : IOrganizationScope
{
    public async Task<IReadOnlyList<OrganizationView>> ListAsync(
        Guid userId,
        bool isAdministrator,
        CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var organizations = isAdministrator
            ? await db.Organizations
                .AsNoTracking()
                .Where(organization => organization.Active)
                .OrderBy(organization => organization.Code)
                .Select(organization => new OrganizationView(
                    organization.Id,
                    organization.Code,
                    organization.Name,
                    organization.Kind,
                    organization.ParentOrganizationId,
                    organization.Active))
                .ToListAsync(cancellationToken)
            : await (
                    from organization in db.Organizations.AsNoTracking()
                    join membership in db.OrganizationMemberships.AsNoTracking()
                        on organization.Id equals membership.OrganizationId
                    where membership.UserId == userId
                        && membership.Active
                        && organization.Active
                    select new OrganizationView(
                        organization.Id,
                        organization.Code,
                        organization.Name,
                        organization.Kind,
                        organization.ParentOrganizationId,
                        organization.Active))
                .ToListAsync(cancellationToken);

        if (!isAdministrator)
        {
            organizations = organizations
                .DistinctBy(organization => organization.Id)
                .OrderBy(organization => organization.Code)
                .ToList();
        }

        await transaction.CommitAsync(cancellationToken);
        return organizations;
    }

    public async Task<bool> CanAccessAsync(
        Guid userId,
        Guid organizationId,
        bool isAdministrator,
        CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var allowed = isAdministrator
            ? await db.Organizations.AsNoTracking()
                .AnyAsync(organization => organization.Id == organizationId, cancellationToken)
            : await db.OrganizationMemberships.AsNoTracking()
                .AnyAsync(
                    membership => membership.UserId == userId
                        && membership.OrganizationId == organizationId
                        && membership.Active,
                    cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return allowed;
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("Organization scope is resolved inside a tenant; none is bound.");
}
