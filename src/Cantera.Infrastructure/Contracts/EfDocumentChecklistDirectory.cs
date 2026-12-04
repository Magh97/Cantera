using Cantera.Application.Abstractions;
using Cantera.Application.Contracts;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Contracts;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Contracts;

/// <summary>
/// T-092 and CTR-01. Reads the document set of the vacancy's template and marks each type with the
/// latest file the application has, or with its absence. The required-first order is the order a
/// person completes it in.
/// </summary>
public sealed class EfDocumentChecklistDirectory(CanteraDbContext db, ICurrentTenant currentTenant)
    : IDocumentChecklistDirectory, IHiringDocumentDirectory
{
    public async Task<DocumentChecklist> ReadAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A checklist runs inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == application.VacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var expected = await (
            from templateDocument in db.JobTemplateDocuments.AsNoTracking()
            join type in db.DocumentTypes.AsNoTracking() on templateDocument.DocumentTypeId equals type.Id
            where templateDocument.TemplateId == vacancy.TemplateId
            select new
            {
                templateDocument.DocumentTypeId,
                type.Key,
                type.Name,
                templateDocument.Required,
            }).ToListAsync(cancellationToken);

        var uploaded = await (
            from document in db.HiringDocuments.AsNoTracking()
            join file in db.StoredFiles.AsNoTracking() on document.FileId equals file.Id
            where document.ApplicationId == applicationId
            select new
            {
                document.DocumentTypeId,
                document.Version,
                FileId = file.Id,
                file.OriginalName,
            }).ToListAsync(cancellationToken);

        var latest = uploaded
            .GroupBy(document => document.DocumentTypeId)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(document => document.Version).First());

        var items = expected
            .Select(document =>
            {
                latest.TryGetValue(document.DocumentTypeId, out var file);

                return new DocumentChecklistItem(
                    document.DocumentTypeId,
                    document.Key,
                    document.Name,
                    document.Required,
                    file is not null,
                    file?.FileId,
                    file?.OriginalName,
                    file?.Version);
            })
            .OrderByDescending(document => document.Required)
            .ThenBy(document => document.Name)
            .ToList();

        var missing = items
            .Where(document => document.Required && !document.Present)
            .Select(document => document.Name)
            .ToList();

        // T-098: the checklist is also where the screen learns whether a contract was already
        // registered, so reloading it can reopen the record instead of offering the form again.
        var contractId = await db.Contracts.AsNoTracking()
            .Where(contract => contract.ApplicationId == applicationId)
            .Select(contract => (Guid?)contract.Id)
            .SingleOrDefaultAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new DocumentChecklist(application.Id, missing.Count == 0, items, missing, contractId);
    }

    public async Task<HiringDocumentView> AddAsync(
        Guid applicationId,
        Guid documentTypeId,
        StoredBlob blob,
        Guid uploadedBy,
        CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A hiring document lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == application.VacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var type = await db.DocumentTypes.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == documentTypeId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The document type does not exist.", field: "documentTypeId");

        var expected = await db.JobTemplateDocuments.AsNoTracking()
            .AnyAsync(
                document => document.TemplateId == vacancy.TemplateId && document.DocumentTypeId == documentTypeId,
                cancellationToken);

        if (!expected)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The vacancy's template does not ask for that document type.",
                field: "documentTypeId");
        }

        var existingFileId = await db.StoredFiles.AsNoTracking()
            .Where(file => file.Sha256 == blob.Sha256)
            .Select(file => (Guid?)file.Id)
            .SingleOrDefaultAsync(cancellationToken);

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

        var version = (short)((await db.HiringDocuments
            .Where(document => document.ApplicationId == applicationId && document.DocumentTypeId == documentTypeId)
            .Select(document => (short?)document.Version)
            .MaxAsync(cancellationToken) ?? 0) + 1);

        var hiringDocument = new HiringDocument
        {
            TenantId = tenantId,
            ApplicationId = applicationId,
            DocumentTypeId = documentTypeId,
            FileId = fileId,
            Version = version,
            UploadedBy = uploadedBy,
        };

        db.HiringDocuments.Add(hiringDocument);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new HiringDocumentView(
            hiringDocument.Id,
            documentTypeId,
            type.Name,
            version,
            fileId,
            blob.OriginalName,
            blob.SizeBytes,
            hiringDocument.UploadedAt);
    }
}
