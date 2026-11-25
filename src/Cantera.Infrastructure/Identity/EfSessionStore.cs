using Cantera.Application.Abstractions;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// Sessions live behind the same tenant binding as sign-in: a refresh token is a row like
/// any other and row-level security has to know which tenant is asking. Rotation is a
/// conditional update, so the database decides who wins a race instead of the application.
/// </summary>
public sealed class EfSessionStore(CanteraDbContext db, IConfiguration configuration) : ISessionStore
{
    public async Task<RefreshToken?> FindRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantBySlugAsync(TenantSlug(), cancellationToken);

        var record = await db.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return record;
    }

    public async Task<UserAccount?> FindUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantBySlugAsync(TenantSlug(), cancellationToken);

        var user = await db.UserAccounts
            .AsNoTracking()
            .SingleOrDefaultAsync(account => account.Id == userId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return user;
    }

    public async Task<bool> RotateAsync(RefreshToken used, RefreshToken issued, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantBySlugAsync(TenantSlug(), cancellationToken);

        var consumed = await db.RefreshTokens
            .Where(token => token.Id == used.Id && token.RotatedAt == null && token.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(token => token.RotatedAt, now), cancellationToken);

        if (consumed == 0)
        {
            await RevokeFamilyCoreAsync(used.FamilyId, now, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        db.RefreshTokens.Add(issued);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantBySlugAsync(TenantSlug(), cancellationToken);

        await RevokeFamilyCoreAsync(familyId, now, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task RevokeFamilyCoreAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.RefreshTokens
            .Where(token => token.FamilyId == familyId && token.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(token => token.RevokedAt, now), cancellationToken);

    public async Task RevokeAllForUserAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantBySlugAsync(TenantSlug(), cancellationToken);

        await db.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(token => token.RevokedAt, now), cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private string TenantSlug() =>
        configuration["Tenant:Slug"]
        ?? throw new InvalidOperationException("Tenant:Slug is not configured. An on-premise install serves exactly one tenant.");
}
