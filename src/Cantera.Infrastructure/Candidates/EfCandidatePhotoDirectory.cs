using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// V2-016. The photo is written through the storage adapter with the photo rules and then linked to
/// the profile. The previous file stays in `stored_file` without a link, and the audit, the candidate
/// event and the process event join the same transaction as the link.
/// </summary>
public sealed class EfCandidatePhotoDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IStorage storage,
    IAuditWriter audit,
    IProcessEventWriter events,
    IClock clock) : ICandidatePhotoDirectory
{
    public async Task<CandidatePhotoView> SaveAsync(
        Guid candidateId,
        Stream content,
        string? fileName,
        Guid? uploadedBy,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The upload needs a file name.", field: "file");
        }

        var blob = await storage.PutPhotoAsync(content, fileName, cancellationToken);
        var now = clock.UtcNow;

        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var candidate = await db.Candidates
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == candidateId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.", field: "candidateId");

        if (candidate.AnonymizedAt is not null)
        {
            throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.", field: "candidateId");
        }

        if (candidate.Blocked)
        {
            throw new DomainException(ErrorCodes.CandidateBlocked, "The candidate is blocked from contact.");
        }

        var profile = await db.CandidateProfiles
            .SingleOrDefaultAsync(row => row.CandidateId == candidateId, cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.Conflict,
                "The candidate needs a profile before a photo.",
                field: "candidateId");

        var file = await db.StoredFiles
            .SingleOrDefaultAsync(row => row.TenantId == TenantId() && row.Sha256 == blob.Sha256, cancellationToken);

        if (file is null)
        {
            file = new StoredFile
            {
                TenantId = TenantId(),
                StorageKey = blob.StorageKey,
                Sha256 = blob.Sha256,
                SizeBytes = blob.SizeBytes,
                Mime = blob.Mime,
                OriginalName = blob.OriginalName,
                UploadedBy = uploadedBy,
            };

            db.StoredFiles.Add(file);
            await db.SaveChangesAsync(cancellationToken);
        }

        var previous = profile.PhotoFileId;
        profile.SetPhoto(file.Id, now);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "candidate_profile",
            entityId: profile.Id,
            action: "photo",
            before: new { photoFileId = previous },
            after: new { photoFileId = file.Id, mime = file.Mime, size = file.SizeBytes },
            reason: null,
            cancellationToken);

        db.CandidateEvents.Add(new CandidateEvent
        {
            TenantId = TenantId(),
            CandidateId = candidateId,
            Kind = "photo.updated",
            ActorId = uploadedBy,
            Payload = new JsonObject
            {
                ["fileId"] = file.Id.ToString("D"),
                ["mime"] = file.Mime,
            },
        });

        await db.SaveChangesAsync(cancellationToken);

        await events.WriteAsync(
            entity: "candidate",
            entityId: candidateId,
            action: "photo.updated",
            organizationId: null,
            data: new { fileId = file.Id, mime = file.Mime, size = file.SizeBytes },
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new CandidatePhotoView(
            file.Id, file.Mime, file.OriginalName, file.SizeBytes, profile.UpdatedAt);
    }

    public async Task<CandidatePhotoView?> GetAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await (
                from profile in db.CandidateProfiles.AsNoTracking()
                join file in db.StoredFiles.AsNoTracking() on profile.PhotoFileId equals file.Id
                where profile.CandidateId == candidateId
                select new { file.Id, file.Mime, file.OriginalName, file.SizeBytes, profile.UpdatedAt })
            .SingleOrDefaultAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return row is null
            ? null
            : new CandidatePhotoView(row.Id, row.Mime, row.OriginalName, row.SizeBytes, row.UpdatedAt);
    }

    public async Task<CandidatePhotoContent?> OpenAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await (
                from profile in db.CandidateProfiles.AsNoTracking()
                join file in db.StoredFiles.AsNoTracking() on profile.PhotoFileId equals file.Id
                where profile.CandidateId == candidateId
                select new { file.StorageKey, file.Mime, file.OriginalName })
            .SingleOrDefaultAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        var content = await storage.OpenReadAsync(row.StorageKey, cancellationToken);
        return new CandidatePhotoContent(content, row.Mime, row.OriginalName);
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A candidate photo is written inside a tenant; none is bound.");
}
