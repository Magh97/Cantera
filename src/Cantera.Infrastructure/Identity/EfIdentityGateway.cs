using Cantera.Application.Abstractions;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// The persistence side of sign-in. Every operation resolves the tenant from the host, opens its
/// own transaction and binds that tenant first, because row-level security has nothing to filter by
/// until a tenant is bound and would answer with zero rows.
/// </summary>
public sealed class EfIdentityGateway(
    CanteraDbContext db,
    ITenantResolver resolver,
    ITenantContext context) : IIdentityGateway
{
    public async Task<UserAccount?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        var tenant = await TenantAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenant.Id, cancellationToken);

        var user = await db.UserAccounts
            .AsNoTracking()
            .SingleOrDefaultAsync(account => account.Email == normalizedEmail, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return user;
    }

    public async Task<UserAccount?> FindByIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        var tenant = await TenantAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenant.Id, cancellationToken);

        var user = await db.UserAccounts
            .AsNoTracking()
            .SingleOrDefaultAsync(account => account.Id == userId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return user;
    }

    public async Task<UserAccount?> FindByExternalSubjectAsync(string subject, CancellationToken cancellationToken)
    {
        var tenant = await TenantAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenant.Id, cancellationToken);

        var user = await db.UserAccounts
            .AsNoTracking()
            .SingleOrDefaultAsync(account => account.ExternalSubject == subject, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return user;
    }

    public async Task<IReadOnlySet<string>> RolesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var tenant = await TenantAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenant.Id, cancellationToken);

        var roles = await (
                from assignment in db.UserRoles
                join role in db.Roles on assignment.RoleId equals role.Id
                where assignment.UserId == userId
                select role.Key)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return roles.ToHashSet(StringComparer.Ordinal);
    }

    public async Task SaveAsync(UserAccount user, RefreshToken? refreshToken, CancellationToken cancellationToken)
    {
        var tenant = await TenantAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenant.Id, cancellationToken);

        db.UserAccounts.Update(user);

        if (refreshToken is not null)
        {
            db.RefreshTokens.Add(refreshToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<TenantIdentity> TenantAsync(CancellationToken cancellationToken) =>
        await resolver.ResolveAsync(context.Host, cancellationToken)
        ?? throw new DomainException(ErrorCodes.TenantNotFound, "This host is not configured for a tenant.");
}
