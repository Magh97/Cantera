using Cantera.Application.Abstractions;
using Cantera.Application.Storage;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Storage;

/// <summary>
/// NFR-2.4. The quota is a tenant setting and the usage is the sum of the stored file sizes.
/// Both are read inside the tenant transaction; a hash already present is already counted, so
/// the duplicate that CVS-03 keeps does not push the tenant over the line.
/// </summary>
public sealed class EfStorageQuota(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : IStorageQuota
{
    public async Task EnsureCanStoreAsync(
        long incomingBytes,
        string sha256,
        CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A quota check happens inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var alreadyStored = await db.StoredFiles
            .AsNoTracking()
            .AnyAsync(file => file.Sha256 == sha256, cancellationToken);

        if (alreadyStored)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var quota = await db.TenantSettings
            .AsNoTracking()
            .Where(setting => setting.TenantId == tenantId)
            .Select(setting => (long?)setting.StorageQuotaBytes)
            .SingleOrDefaultAsync(cancellationToken) ?? 0;

        var used = await db.StoredFiles
            .AsNoTracking()
            .SumAsync(file => (long?)file.SizeBytes, cancellationToken) ?? 0;

        await transaction.CommitAsync(cancellationToken);

        if (quota > 0 && used + incomingBytes > quota)
        {
            throw new DomainException(
                ErrorCodes.StorageQuotaExceeded,
                "The tenant storage quota is exhausted.",
                field: "file");
        }
    }
}
