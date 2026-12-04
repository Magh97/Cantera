using Cantera.Application.Abstractions;
using Cantera.Application.Contracts;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Contracts;

/// <summary>
/// T-092 and CTR-01. Reads the document set of the vacancy's template and marks each type with the
/// latest file the application has, or with its absence. The required-first order is the order a
/// person completes it in.
/// </summary>
public sealed class EfDocumentChecklistDirectory(CanteraDbContext db, ICurrentTenant currentTenant)
    : IDocumentChecklistDirectory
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

        await transaction.CommitAsync(cancellationToken);

        return new DocumentChecklist(application.Id, missing.Count == 0, items, missing);
    }
}
