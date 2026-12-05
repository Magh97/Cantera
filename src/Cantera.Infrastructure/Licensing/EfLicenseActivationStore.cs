using Cantera.Application.Abstractions;
using Cantera.Application.Licensing;
using Cantera.Domain.Tenancy;
using Cantera.Infrastructure.Licensing;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Licensing;

/// <summary>
/// TEN-05. Writes the verified file where <see cref="FileLicenseStatusReader"/> reads it and keeps
/// the row that says which licence this installation accepted. The file goes first because it is
/// what sign-in consults; the row is the record, and a failure to write it does not serve a licence
/// the operator did not activate.
/// </summary>
public sealed class EfLicenseActivationStore(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    FileLicenseStatusReader file,
    IAuditWriter audit,
    IClock clock) : ILicenseActivationStore
{
    public async Task<LicenseView> ActivateAsync(
        LicenseStatus verified,
        byte[] signature,
        string document,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A license belongs to a tenant; none is bound.");

        var path = file.LicensePath();
        var directory = Path.GetDirectoryName(path);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        await File.WriteAllTextAsync(temporary, document, cancellationToken);
        File.Move(temporary, path, overwrite: true);

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var row = await db.Licenses.SingleOrDefaultAsync(candidate => candidate.TenantId == tenantId, cancellationToken);
        var before = row is null ? null : Snapshot(row);

        if (row is null)
        {
            row = new License { TenantId = tenantId };
            db.Licenses.Add(row);
        }

        row.LicenseKey = verified.Key!;
        row.Seats = verified.Seats!.Value;
        row.IssuedAt = verified.IssuedOn!.Value;
        row.ExpiresAt = verified.ExpiresOn;
        row.Signature = signature;
        row.ActivatedAt = clock.UtcNow;

        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "license",
            row.Id,
            "activate",
            before,
            Snapshot(row),
            null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return LicenseView.From(verified);
    }

    private static object Snapshot(License row) => new
    {
        key = row.LicenseKey,
        seats = row.Seats,
        issuedOn = row.IssuedAt,
        expiresOn = row.ExpiresAt,
    };
}
