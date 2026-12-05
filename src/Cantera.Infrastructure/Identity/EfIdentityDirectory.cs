using Cantera.Application.Abstractions;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// Reads the account and its roles for an authenticated request. The tenant comes from
/// the signed token, not from a header, so a caller cannot ask for another tenant's rows
/// by editing a request.
/// </summary>
public sealed class EfIdentityDirectory(CanteraDbContext db) : IIdentityDirectory
{
    public async Task<SessionUser?> FindSessionUserAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenantId, cancellationToken);

        var user = await db.UserAccounts
            .AsNoTracking()
            .SingleOrDefaultAsync(account => account.Id == userId, cancellationToken);

        if (user is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var roles = await db.UserRoles
            .AsNoTracking()
            .Where(userRole => userRole.UserId == userId)
            .Join(db.Roles, userRole => userRole.RoleId, role => role.Id, (_, role) => role.Key)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new SessionUser(
            user.Id,
            user.TenantId,
            user.Email,
            user.FullName,
            user.Active,
            user.MfaSecretEncrypted is { Length: > 0 },
            roles.ToHashSet(StringComparer.Ordinal));
    }

    public async Task<IReadOnlyList<TenantRole>> ListRolesAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenantId, cancellationToken);

        var roles = await db.Roles
            .AsNoTracking()
            .OrderBy(role => role.Key)
            .Select(role => new TenantRole(role.Id, role.Key, role.Name, role.Fixed))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return roles;
    }
}
