using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Documents;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cantera.Infrastructure.Catalogs;

/// <summary>
/// Document types and the checklist of one template, inside the tenant the guard bound. The set
/// is replaced in one transaction: delete and insert together, so a failure leaves the previous
/// checklist instead of half of the new one.
/// </summary>
public sealed class EfDocumentDirectory(CanteraDbContext db, ICurrentTenant currentTenant) : IDocumentDirectory
{
    public async Task<IReadOnlyList<DocumentTypeView>> ListTypesAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        // How many templates ask for this type: the catalogue marks the ones in use, because a
        // type nothing asks for is a type somebody can retire without fear.
        var usage = await db.JobTemplateDocuments
            .AsNoTracking()
            .GroupBy(document => document.DocumentTypeId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Key, row => row.Count, cancellationToken);

        var types = await db.DocumentTypes
            .AsNoTracking()
            .OrderBy(type => type.Key)
            .Select(type => new DocumentTypeView(type.Id, type.Key, type.Name, type.IsBuiltin, type.Active, 0))
            .ToListAsync(cancellationToken);

        types = types.Select(type => type with { TemplateCount = usage.GetValueOrDefault(type.Id) }).ToList();

        await transaction.CommitAsync(cancellationToken);
        return types;
    }

    public async Task<DocumentTypeView> AddTypeAsync(DocumentType type, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.DocumentTypes.Add(type);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "That type key already exists in this tenant.", field: "key");
        }

        await transaction.CommitAsync(cancellationToken);

        return new DocumentTypeView(type.Id, type.Key, type.Name, type.IsBuiltin, type.Active, 0);
    }

    public async Task<IReadOnlyList<TemplateDocumentView>> ListOfTemplateAsync(Guid templateId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var set = await ReadAsync(templateId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return set;
    }

    public async Task<IReadOnlyList<TemplateDocumentView>> ReplaceOfTemplateAsync(
        Guid templateId, IReadOnlyCollection<TemplateDocumentDraft> documents, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var known = await db.DocumentTypes.AsNoTracking().Select(type => type.Id).ToListAsync(cancellationToken);
        var unknown = documents.Where(document => !known.Contains(document.DocumentTypeId)).Select(document => document.DocumentTypeId).ToList();

        if (unknown.Count > 0)
        {
            throw new DomainException(
                ErrorCodes.NotFound,
                $"The document type {unknown[0]} does not exist in this tenant.",
                field: "documents");
        }

        await db.JobTemplateDocuments
            .Where(document => document.TemplateId == templateId)
            .ExecuteDeleteAsync(cancellationToken);

        var tenantId = currentTenant.TenantId!.Value;

        foreach (var document in documents)
        {
            db.JobTemplateDocuments.Add(new JobTemplateDocument
            {
                TenantId = tenantId,
                TemplateId = templateId,
                DocumentTypeId = document.DocumentTypeId,
                Required = document.Required,
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        var set = await ReadAsync(templateId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return set;
    }

    private async Task<List<TemplateDocumentView>> ReadAsync(Guid templateId, CancellationToken cancellationToken)
    {
        // Ordered before projecting to the record: EF translates a sort over the joined columns,
        // not over a constructed type.
        var rows = await db.JobTemplateDocuments
            .AsNoTracking()
            .Where(document => document.TemplateId == templateId)
            .Join(
                db.DocumentTypes,
                document => document.DocumentTypeId,
                type => type.Id,
                (document, type) => new { type.Id, type.Key, type.Name, document.Required })
            .OrderBy(row => row.Key)
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new TemplateDocumentView(row.Id, row.Key, row.Name, row.Required))
            .ToList();
    }

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A document query runs inside a tenant; none is bound.");

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenantId, cancellationToken);

        return transaction;
    }
}

