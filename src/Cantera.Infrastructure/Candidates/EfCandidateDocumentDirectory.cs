using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// V2-017. The checklist reads the template of the latest active application; without one it falls
/// back to the builtin types except `otro`. The current document of each type is the version the
/// review acts on, and a required type without an approved current row keeps the checklist incomplete.
/// </summary>
public sealed class EfCandidateDocumentDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : ICandidateDocumentDirectory
{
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
