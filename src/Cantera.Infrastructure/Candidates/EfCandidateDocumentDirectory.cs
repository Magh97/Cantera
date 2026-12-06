using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Application.Notifications;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Nodes;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// V2-017. The checklist reads the template of the latest active application; without one it falls
/// back to the builtin types except `otro`. The current document of each type is the version the
/// review acts on, and a required type without an approved current row keeps the checklist incomplete.
/// </summary>
public sealed class EfCandidateDocumentDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IStorage storage,
    IAuditWriter audit,
    IProcessEventWriter events,
    INotifier notifier,
    IClock clock) : ICandidateDocumentDirectory
{
    public async Task<CandidateDocumentChecklist> ChecklistForApplicationAsync(
        Guid applicationId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var candidateId = await db.Applications.AsNoTracking()
            .Where(application => application.Id == applicationId)
            .Select(application => (Guid?)application.CandidateId)
            .SingleOrDefaultAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        if (candidateId is not { } candidate)
        {
            throw new DomainException(ErrorCodes.NotFound, "The application does not exist.", field: "applicationId");
        }

        return await ChecklistAsync(candidate, cancellationToken);
    }

    public async Task<CandidateDocumentView> UploadAsync(
        Guid candidateId,
        Guid documentTypeId,
        Stream content,
        string? fileName,
        string? mime,
        string? reason,
        Guid? uploadedBy,
        CancellationToken cancellationToken)
    {
        if (documentTypeId == Guid.Empty)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The upload names its document type.", field: "documentTypeId");
        }

        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The upload needs a file name.", field: "file");
        }

        var checklist = await ChecklistAsync(candidateId, cancellationToken);

        if (checklist.Items.All(item => item.DocumentTypeId != documentTypeId))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The candidate checklist does not ask for that document type.",
                field: "documentTypeId");
        }

        var blob = await storage.PutAsync(
            content,
            fileName,
            string.IsNullOrWhiteSpace(mime) ? "application/octet-stream" : mime,
            cancellationToken);

        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var candidate = await RequireCandidateAsync(candidateId, cancellationToken);
        var type = await db.DocumentTypes.AsNoTracking()
            .SingleAsync(row => row.Id == documentTypeId, cancellationToken);

        var current = await db.CandidateDocuments
            .SingleOrDefaultAsync(row => row.CandidateId == candidateId
                && row.DocumentTypeId == documentTypeId
                && row.Current, cancellationToken);

        if (current?.Status == CandidateDocumentStatus.Approved && string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "Replacing an approved document needs a reason.",
                field: "reason");
        }

        var version = (short)((await db.CandidateDocuments
            .Where(row => row.CandidateId == candidateId && row.DocumentTypeId == documentTypeId)
            .MaxAsync(row => (short?)row.Version, cancellationToken) ?? 0) + 1);

        current?.Supersede();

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

        var document = CandidateDocument.Create(
            TenantId(), candidateId, documentTypeId, file.Id, version, now);

        db.CandidateDocuments.Add(document);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "candidate_document",
            entityId: document.Id,
            action: "upload",
            before: current is null
                ? null
                : new { currentId = current.Id, status = CandidateDocumentWords.ToDatabase(current.Status) },
            after: new
            {
                candidateId,
                documentTypeId,
                version,
                fileId = file.Id,
                status = CandidateDocumentWords.ToDatabase(document.Status),
            },
            reason: reason,
            cancellationToken);

        db.CandidateEvents.Add(new CandidateEvent
        {
            TenantId = TenantId(),
            CandidateId = candidateId,
            Kind = "document.uploaded",
            ActorId = uploadedBy,
            Payload = new JsonObject
            {
                ["documentTypeId"] = documentTypeId.ToString("D"),
                ["version"] = version,
                ["fileId"] = file.Id.ToString("D"),
            },
        });

        await db.SaveChangesAsync(cancellationToken);

        await events.WriteAsync(
            entity: "candidate",
            entityId: candidateId,
            action: "document.uploaded",
            organizationId: null,
            data: new { documentTypeId, version, fileId = file.Id },
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new CandidateDocumentView(
            document.Id,
            candidateId,
            documentTypeId,
            type.Key,
            type.Name,
            version,
            CandidateDocumentWords.ToDatabase(document.Status),
            null,
            file.Id,
            file.OriginalName,
            file.SizeBytes,
            document.CreatedAt);
    }

    public async Task<CandidateDocumentView> ReviewAsync(
        Guid candidateId,
        Guid documentId,
        bool approve,
        string? reason,
        Guid reviewerId,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var candidate = await RequireCandidateAsync(candidateId, cancellationToken);

        var document = await db.CandidateDocuments
            .SingleOrDefaultAsync(row => row.Id == documentId
                && row.CandidateId == candidateId
                && row.Current, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The document does not exist.", field: "documentId");

        var type = await db.DocumentTypes.AsNoTracking()
            .SingleAsync(row => row.Id == document.DocumentTypeId, cancellationToken);
        var file = await db.StoredFiles.AsNoTracking()
            .SingleAsync(row => row.Id == document.FileId, cancellationToken);

        var previousStatus = CandidateDocumentWords.ToDatabase(document.Status);
        var previousReason = document.ReviewReason;

        if (approve)
        {
            document.Approve(reviewerId, now);
        }
        else
        {
            document.Reject(reviewerId, reason ?? string.Empty, now);
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "candidate_document",
            entityId: document.Id,
            action: "review",
            before: new { status = previousStatus, reason = previousReason },
            after: new
            {
                status = CandidateDocumentWords.ToDatabase(document.Status),
                reason = document.ReviewReason,
            },
            reason: approve ? null : document.ReviewReason,
            cancellationToken);

        db.CandidateEvents.Add(new CandidateEvent
        {
            TenantId = TenantId(),
            CandidateId = candidateId,
            Kind = "document.reviewed",
            ActorId = reviewerId,
            Payload = new JsonObject
            {
                ["documentId"] = document.Id.ToString("D"),
                ["documentTypeId"] = document.DocumentTypeId.ToString("D"),
                ["status"] = CandidateDocumentWords.ToDatabase(document.Status),
                ["reason"] = document.ReviewReason,
            },
        });

        await db.SaveChangesAsync(cancellationToken);

        await events.WriteAsync(
            entity: "candidate",
            entityId: candidateId,
            action: "document.reviewed",
            organizationId: null,
            data: new
            {
                documentId = document.Id,
                documentTypeId = document.DocumentTypeId,
                status = CandidateDocumentWords.ToDatabase(document.Status),
            },
            cancellationToken);

        // V2-028. The candidate learns the decision in the outbox the worker already drains.
        if (!string.IsNullOrWhiteSpace(candidate.Email))
        {
            await notifier.QueueAsync(
                [
                    new RequestNotification(
                        approve
                            ? NotificationKeys.CandidateDocumentApproved
                            : NotificationKeys.CandidateDocumentRejected,
                        candidate.Email,
                        document.Id),
                ],
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return new CandidateDocumentView(
            document.Id,
            candidateId,
            document.DocumentTypeId,
            type.Key,
            type.Name,
            document.Version,
            CandidateDocumentWords.ToDatabase(document.Status),
            document.ReviewReason,
            file.Id,
            file.OriginalName,
            file.SizeBytes,
            document.CreatedAt);
    }

    public async Task NotifyMissingAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == candidateId, cancellationToken);

        if (candidate is not null && !string.IsNullOrWhiteSpace(candidate.Email))
        {
            await notifier.QueueAsync(
                [
                    new RequestNotification(
                        NotificationKeys.CandidateDocumentsMissing,
                        candidate.Email,
                        candidateId),
                ],
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<Candidate> RequireCandidateAsync(Guid candidateId, CancellationToken cancellationToken)
    {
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

        return candidate;
    }

    public async Task<CandidateDocumentChecklist> ChecklistAsync(
        Guid candidateId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var exists = await db.Candidates.AsNoTracking()
            .AnyAsync(candidate => candidate.Id == candidateId, cancellationToken);

        if (!exists)
        {
            throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.", field: "candidateId");
        }

        var vacancyId = await db.Applications.AsNoTracking()
            .Where(application => application.CandidateId == candidateId
                && application.Status == ApplicationStatus.Active)
            .OrderByDescending(application => application.CurrentSince)
            .ThenByDescending(application => application.Id)
            .Select(application => (Guid?)application.VacancyId)
            .FirstOrDefaultAsync(cancellationToken);

        var required = vacancyId is { } vacancy
            ? await (
                from row in db.Vacancies.AsNoTracking()
                join templateDocument in db.JobTemplateDocuments.AsNoTracking()
                    on row.TemplateId equals templateDocument.TemplateId
                join type in db.DocumentTypes.AsNoTracking()
                    on templateDocument.DocumentTypeId equals type.Id
                where row.Id == vacancy
                select new RequiredType(type.Id, type.Key, type.Name, templateDocument.Required))
                .ToListAsync(cancellationToken)
            : [];

        if (vacancyId is null)
        {
            required = await db.DocumentTypes.AsNoTracking()
                .Where(type => type.Active && type.Key != "other")
                .OrderBy(type => type.Key)
                .Select(type => new RequiredType(type.Id, type.Key, type.Name, true))
                .ToListAsync(cancellationToken);
        }

        var typeIds = required.Select(type => type.Id).ToList();

        var documents = await (
            from document in db.CandidateDocuments.AsNoTracking()
            join file in db.StoredFiles.AsNoTracking() on document.FileId equals file.Id
            where document.CandidateId == candidateId
                && document.Current
                && typeIds.Contains(document.DocumentTypeId)
            select new
            {
                document.Id,
                document.DocumentTypeId,
                document.Status,
                document.ReviewReason,
                document.FileId,
                document.Version,
                file.OriginalName,
            }).ToListAsync(cancellationToken);

        var byType = documents.ToDictionary(document => document.DocumentTypeId);

        var items = required
            .Select(type =>
            {
                byType.TryGetValue(type.Id, out var document);

                return new CandidateDocumentItem(
                    type.Id,
                    type.Key,
                    type.Name,
                    type.Required,
                    document?.Id,
                    document is null ? null : CandidateDocumentWords.ToDatabase(document.Status),
                    document?.ReviewReason,
                    document?.FileId,
                    document?.OriginalName,
                    document?.Version);
            })
            .OrderByDescending(item => item.Required)
            .ThenBy(item => item.Name, StringComparer.Ordinal)
            .ToList();

        await transaction.CommitAsync(cancellationToken);

        var requiredItems = items.Where(item => item.Required).ToList();

        return new CandidateDocumentChecklist(
            candidateId,
            requiredItems.All(item => item.Status == "approved"),
            requiredItems.Count,
            requiredItems.Count(item => item.Status == "approved"),
            requiredItems.Count(item => item.Status == "rejected"),
            requiredItems.Count(item => item.Status is null or "pending"),
            items);
    }

    private sealed record RequiredType(Guid Id, string Key, string Name, bool Required);

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A document checklist is read inside a tenant; none is bound.");
}
