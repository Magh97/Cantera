using Cantera.Application.Abstractions;
using Cantera.Application.Intakes;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Intakes;

/// <summary>
/// CVS-03. Turns a written blob into a receipt. The file is looked up by hash inside the tenant
/// first: if the bytes are already here the receipt points at the existing file and is marked
/// <c>duplicate</c>, which is what lets a queue explain why a CV arrived twice without storing it
/// twice.
/// </summary>
public sealed class EfIntakeDirectory(CanteraDbContext db, ICurrentTenant currentTenant) : IIntakeDirectory
{
    public async Task<bool> HasMessageAsync(string messageId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An intake lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var seen = await db.Intakes.AnyAsync(intake => intake.MessageId == messageId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return seen;
    }

    public async Task<IntakeView> RecordAsync(
        StoredBlob blob,
        string fromAddress,
        string? subject,
        DateTimeOffset receivedAt,
        Guid? uploadedBy,
        string? messageId,
        CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An intake lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var existingFileId = await db.StoredFiles
            .Where(file => file.Sha256 == blob.Sha256)
            .Select(file => (Guid?)file.Id)
            .SingleOrDefaultAsync(cancellationToken);

        var duplicate = existingFileId is not null;

        Guid fileId;
        if (existingFileId is { } known)
        {
            fileId = known;
        }
        else
        {
            var file = new StoredFile
            {
                TenantId = tenantId,
                StorageKey = blob.StorageKey,
                Sha256 = blob.Sha256,
                SizeBytes = blob.SizeBytes,
                Mime = blob.Mime,
                OriginalName = blob.OriginalName,
                UploadedBy = uploadedBy,
            };

            db.StoredFiles.Add(file);
            fileId = file.Id;
        }

        var intake = new Intake
        {
            TenantId = tenantId,
            MessageId = messageId,
            FromAddress = fromAddress,
            Subject = subject,
            ReceivedAt = receivedAt,
            FileId = fileId,
            Status = duplicate ? IntakeStatus.Duplicate : IntakeStatus.Unrouted,
        };

        db.Intakes.Add(intake);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new IntakeView(
            intake.Id,
            WordOf(intake.Status),
            fileId,
            blob.Sha256,
            blob.OriginalName,
            blob.SizeBytes,
            blob.Mime,
            fromAddress,
            subject,
            receivedAt);
    }

    private static string WordOf(IntakeStatus status) => status switch
    {
        IntakeStatus.Unrouted => "unrouted",
        IntakeStatus.Routed => "routed",
        IntakeStatus.Rejected => "rejected",
        _ => "duplicate",
    };
}
