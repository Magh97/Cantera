using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Templates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;

namespace Cantera.Application.Catalogs.Documents;

public sealed record DocumentTypeView(Guid Id, string Key, string Name, bool Builtin, bool Active, int TemplateCount);

public sealed record TemplateDocumentView(Guid DocumentTypeId, string Key, string Name, bool Required);

public sealed record TemplateDocumentDraft(Guid DocumentTypeId, bool Required);

/// <summary>
/// The hiring document checklist of a template. The set is replaced whole, like the role set:
/// a checklist edited item by item has intermediate states nobody asked for.
/// </summary>
public interface IDocumentDirectory
{
    Task<IReadOnlyList<DocumentTypeView>> ListTypesAsync(CancellationToken cancellationToken);

    Task<DocumentTypeView> AddTypeAsync(DocumentType type, CancellationToken cancellationToken);

    Task<IReadOnlyList<TemplateDocumentView>> ListOfTemplateAsync(Guid templateId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TemplateDocumentView>> ReplaceOfTemplateAsync(
        Guid templateId, IReadOnlyCollection<TemplateDocumentDraft> documents, CancellationToken cancellationToken);
}

/// <summary>
/// TPL-10 and TPL-11. The duplicate check happens before the write, so the client gets
/// `VALIDATION_FAILED` naming the type instead of a primary-key error from Postgres.
/// </summary>
public sealed class DocumentHandlers(IDocumentDirectory documents, ITemplateDirectory templates, ICurrentTenant currentTenant)
{
    public Task<IReadOnlyList<DocumentTypeView>> ListTypesAsync(CancellationToken cancellationToken) =>
        documents.ListTypesAsync(cancellationToken);

    public async Task<DocumentTypeView> AddTypeAsync(string? key, string? name, CancellationToken cancellationToken)
    {
        var normalized = (key ?? string.Empty).Trim().ToLowerInvariant();

        if (normalized.Length is < 2 or > 30)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The type key is 2 to 30 characters.", field: "key");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The type needs a name.", field: "name");
        }

        var type = new DocumentType
        {
            TenantId = currentTenant.TenantId
                ?? throw new InvalidOperationException("A document type lives inside a tenant; none is bound."),
            Key = normalized,
            Name = name.Trim(),
        };

        return await documents.AddTypeAsync(type, cancellationToken);
    }

    public async Task<IReadOnlyList<TemplateDocumentView>> ReplaceAsync(
        Guid templateId, IReadOnlyCollection<TemplateDocumentDraft>? drafts, CancellationToken cancellationToken)
    {
        _ = await templates.FindAsync(templateId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The template does not exist.");

        var wanted = drafts ?? [];

        var duplicates = wanted
            .GroupBy(draft => draft.DocumentTypeId)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToList();

        if (duplicates.Count > 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A document type appears twice in the checklist; one line per type.",
                field: "documents");
        }

        return await documents.ReplaceOfTemplateAsync(templateId, wanted, cancellationToken);
    }
}


