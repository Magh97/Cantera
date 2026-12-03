using Cantera.Application.Abstractions;
using Cantera.Application.Iam.Users;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// Accounts and their role sets, inside the tenant the guard bound. The unique index on the
/// lowercased email is the authority for duplicates: two administrators creating the same
/// address at the same time cannot both win.
/// </summary>
public sealed class EfUserDirectory(CanteraDbContext db, ICurrentTenant currentTenant, IAuditWriter audit) : IUserDirectory
{
    public async Task<(IReadOnlyList<UserWithRoles> Items, int Total)> ListAsync(int page, int size, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var query = db.UserAccounts.AsNoTracking();
        var total = await query.CountAsync(cancellationToken);

        var accounts = await query
            .OrderBy(account => account.Email)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);

        var roles = await RolesByUserAsync(accounts.Select(account => account.Id).ToList(), cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return (accounts
            .Select(account => new UserWithRoles(account, roles.GetValueOrDefault(account.Id) ?? []))
            .ToList(), total);
    }

    public async Task<UserWithRoles?> FindAsync(Guid id, CancellationToken cancellationToken)
    {        await using var transaction = await BeginAsync(cancellationToken);

        var account = await db.UserAccounts.AsNoTracking().SingleOrDefaultAsync(user => user.Id == id, cancellationToken);

        if (account is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var roles = await db.UserRoles
            .AsNoTracking()
            .Where(userRole => userRole.UserId == id)
            .Join(db.Roles, userRole => userRole.RoleId, role => role.Id, (_, role) => role.Key)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return new UserWithRoles(account, roles);
    }

    public async Task<IReadOnlyList<Role>> RolesAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var roles = await db.Roles.AsNoTracking().OrderBy(role => role.Key).ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return roles;
    }

    /// <summary>
    /// The addresses that hold a role. A notification for "dirección" is not one person, so the
    /// outbox gets a row per address and the sender stays unaware of roles.
    /// </summary>
    public async Task<IReadOnlyList<string>> EmailsInRoleAsync(string roleKey, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var emails = await db.UserRoles
            .AsNoTracking()
            .Join(db.Roles, userRole => userRole.RoleId, role => role.Id, (userRole, role) => new { userRole, role })
            .Join(db.UserAccounts, pair => pair.userRole.UserId, account => account.Id, (pair, account) => new { pair.role, account })
            .Where(pair => pair.role.Key == roleKey && pair.account.Active)
            .Select(pair => pair.account.Email)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return emails;
    }

    public async Task<int> CountActiveAdministratorsAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var count = await db.UserRoles
            .AsNoTracking()
            .Join(db.Roles, userRole => userRole.RoleId, role => role.Id, (userRole, role) => new { userRole, role })
            .Join(db.UserAccounts, pair => pair.userRole.UserId, account => account.Id, (pair, account) => new { pair.role, account })
            .CountAsync(pair => pair.role.Key == RoleKeys.Administrator && pair.account.Active, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return count;
    }

    public async Task<UserAccount> AddAsync(UserAccount user, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.UserAccounts.Add(user);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.EmailAlreadyExists,
                "That email is already used in this tenant.",
                field: "email");
        }

        await transaction.CommitAsync(cancellationToken);
        return user;
    }

    public async Task UpdateAsync(UserAccount user, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.UserAccounts.Update(user);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.EmailAlreadyExists,
                "That email is already used in this tenant.",
                field: "email");
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ReplaceRolesAsync(
        Guid userId, IReadOnlyCollection<string> roleKeys, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var wanted = roleKeys.Distinct(StringComparer.Ordinal).ToList();
        var available = await db.Roles.AsNoTracking().ToListAsync(cancellationToken);

        var unknown = wanted.Where(key => available.All(role => role.Key != key)).ToList();

        if (unknown.Count > 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"Unknown roles: {string.Join(", ", unknown)}. The roles are fixed and seeded per tenant.",
                field: "roles");
        }

        var previous = await db.UserRoles
            .AsNoTracking()
            .Where(userRole => userRole.UserId == userId)
            .Join(db.Roles, userRole => userRole.RoleId, role => role.Id, (_, role) => role.Key)
            .OrderBy(key => key)
            .ToListAsync(cancellationToken);

        await db.UserRoles
            .Where(userRole => userRole.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        var tenantId = currentTenant.TenantId!.Value;
        var roles = available.Where(role => wanted.Contains(role.Key, StringComparer.Ordinal)).ToList();

        foreach (var role in roles)
        {
            db.UserRoles.Add(new UserRole { TenantId = tenantId, UserId = userId, RoleId = role.Id });
        }

        await db.SaveChangesAsync(cancellationToken);

        var applied = roles.Select(role => role.Key).Order(StringComparer.Ordinal).ToList();

        // AUD-01: the role change and its evidence are one transaction. A failure here rolls the
        // change back, which is why the writer does not commit on its own.
        await audit.WriteAsync(
            entity: "user_role",
            entityId: userId,
            action: "replace",
            before: new { roles = previous },
            after: new { roles = applied },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return applied;
    }

    private async Task<Dictionary<Guid, IReadOnlyList<string>>> RolesByUserAsync(
        List<Guid> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        var rows = await db.UserRoles
            .AsNoTracking()
            .Where(userRole => userIds.Contains(userRole.UserId))
            .Join(db.Roles, userRole => userRole.RoleId, role => role.Id, (userRole, role) => new { userRole.UserId, role.Key })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(row => row.UserId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)group.Select(row => row.Key).ToList());
    }

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A user query runs inside a tenant; none is bound.");

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenantId, cancellationToken);

        return transaction;
    }
}

