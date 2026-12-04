using Cantera.Domain.Pipeline;

namespace Cantera.Application.Contracts;

/// <summary>CTR-01. One type of the template's checklist, with the latest file when there is one.</summary>
public sealed record DocumentChecklistItem(
    Guid DocumentTypeId,
    string Key,
    string Name,
    bool Required,
    bool Present,
    Guid? FileId,
    string? FileName,
    short? Version);

public sealed record DocumentChecklist(
    Guid ApplicationId,
    bool Complete,
    IReadOnlyList<DocumentChecklistItem> Items,
    IReadOnlyList<string> MissingRequired,
    Guid? ContractId);

public interface IDocumentChecklistDirectory
{
    Task<DocumentChecklist> ReadAsync(Guid applicationId, CancellationToken cancellationToken);
}

/// <summary>
/// T-092 and CTR-01. The checklist is the vacancy template's document set, not a global list: the
/// required copy of an identification is required because that template asked for it. A type is
/// present when the application has a file of that type, and the latest version is the one shown.
/// </summary>
public sealed class DocumentChecklistQueries(IDocumentChecklistDirectory documents)
{
    public Task<DocumentChecklist> HandleAsync(Guid applicationId, CancellationToken cancellationToken) =>
        documents.ReadAsync(applicationId, cancellationToken);
}
