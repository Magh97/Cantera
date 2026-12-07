using Cantera.Application.Abstractions;
using Cantera.Application.Clients;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Clients;

/// <summary>V2-121. A client account is born with its client role and its single membership.</summary>
public sealed class EfClientUserDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IPasswordHasher passwords,
    IAuditWriter audit,
    IClock clock) : IClientUserDirectory
{
    public async Task<ClientUserView> CreateAsync(
        Guid organizationId, string? email, string? fullName, string? password, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A client user is created inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var organization = await db.Organizations.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == organizationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The organization does not exist.");

        if (organization.Kind != OrganizationKinds.Client)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "A client user belongs to a client organization.", "organizationId");
        }

        var normalized = email!.Trim().ToLowerInvariant();

        var exists = await db.UserAccounts.AsNoTracking()
            .AnyAsync(row => row.Email == normalized, cancellationToken);

        if (exists)
        {
            throw new DomainException(
                ErrorCodes.EmailAlreadyExists, "That email already has an account.", "email");
        }

        var account = new UserAccount { TenantId = tenantId };
        account.Register(normalized, fullName!.Trim());
        account.PasswordHash = await passwords.HashAsync(password!, cancellationToken);

        db.UserAccounts.Add(account);

        var role = await db.Roles.AsNoTracking()
            .SingleAsync(row => row.Key == RoleKeys.Client, cancellationToken);

        db.UserRoles.Add(new UserRole { TenantId = tenantId, UserId = account.Id, RoleId = role.Id });
        db.OrganizationMemberships.Add(new OrganizationMembership
        {
            TenantId = tenantId,
            OrganizationId = organizationId,
            UserId = account.Id,
            RoleId = role.Id,
            CreatedAt = clock.UtcNow,
        });

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "user_account",
            entityId: account.Id,
            action: "create_client",
            before: null,
            after: new { email = normalized, organizationId },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new ClientUserView(account.Id, organizationId, normalized, account.FullName);
    }
}
