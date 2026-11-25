using Cantera.Application.Abstractions;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// The persistence side of sign-in. Every operation opens its own transaction and binds
/// the installation tenant first, because row-level security has nothing to filter by
/// until a tenant is bound and would answer with zero rows.
/// </summary>
public sealed class EfIdentityGateway(CanteraDbContext db, IConfiguration configuration) : IIdentityGateway
{
    public async Task<UserAccount?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantBySlugAsync(TenantSlug(), cancellationToken);

        var user = await db.UserAccounts
            .AsNoTracking()
            .SingleOrDefaultAsync(account => account.Email == normalizedEmail, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return user;
    }

    public async Task SaveAsync(UserAccount user, RefreshToken? refreshToken, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantBySlugAsync(TenantSlug(), cancellationToken);

        db.UserAccounts.Update(user);

        if (refreshToken is not null)
        {
            db.RefreshTokens.Add(refreshToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private string TenantSlug() =>
        configuration["Tenant:Slug"]
        ?? throw new InvalidOperationException("Tenant:Slug is not configured. An on-premise install serves exactly one tenant.");
}
