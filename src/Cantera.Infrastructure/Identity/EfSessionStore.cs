using Cantera.Application.Abstractions;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// Sessions live behind the same host-resolved tenant binding as sign-in: a refresh token is a row
/// like any other and row-level security has to know which tenant is asking. Rotation is a
/// conditional update, so the database decides who wins a race instead of the application.
/// </summary>
public sealed class EfSessionStore(
    CanteraDbContext db,
    ITenantResolver resolver,
    ITenantContext context) : ISessionStore
{
    public async Task<RefreshToken?> FindRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken)
    {
        var tenant = await TenantAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenant.Id, cancellationToken);

        var record = await db.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return record;
    }

    public async Task<UserAccount?> FindUserAsync(Guid userId, CancellationToken cancellationToken)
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

    public async Task<bool> RotateAsync(RefreshToken used, RefreshToken issued, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var tenant = await TenantAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenant.Id, cancellationToken);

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
        var tenant = await TenantAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenant.Id, cancellationToken);

        await RevokeFamilyCoreAsync(familyId, now, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task RevokeFamilyCoreAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.RefreshTokens
            .Where(token => token.FamilyId == familyId && token.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(token => token.RevokedAt, now), cancellationToken);

    public async Task RevokeAllForUserAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var tenant = await TenantAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenant.Id, cancellationToken);

        await db.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(token => token.RevokedAt, now), cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<TenantIdentity> TenantAsync(CancellationToken cancellationToken) =>
        await resolver.ResolveAsync(context.Host, cancellationToken)
        ?? throw new DomainException(ErrorCodes.TenantNotFound, "This host is not configured for a tenant.");
}
