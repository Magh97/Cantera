using Cantera.Domain.Candidates;
using Cantera.Domain.Common;

namespace Cantera.Application.Candidates;

/// <summary>V2-017. One line of the document checklist: what the record asks for and what it has.</summary>
public sealed record CandidateDocumentItem(
    Guid DocumentTypeId,
    string Key,
    string Name,
    bool Required,
    Guid? DocumentId,
    string? Status,
    string? Reason,
    Guid? FileId,
    string? FileName,
    short? Version);

/// <summary>V2-017. The checklist and the counts the review screen and the contract read.</summary>
public sealed record CandidateDocumentChecklist(
    Guid CandidateId,
    bool Complete,
    int Required,
    int Approved,
    int Rejected,
    int Pending,
    IReadOnlyList<CandidateDocumentItem> Items);

/// <summary>V2-018. The version an upload answers with.</summary>
public sealed record CandidateDocumentView(
    Guid Id,
    Guid CandidateId,
    Guid DocumentTypeId,
    string DocumentTypeKey,
    string DocumentTypeName,
    short Version,
    string Status,
    string? Reason,
    Guid FileId,
    string FileName,
    long SizeBytes,
    DateTimeOffset UploadedAt);

/// <summary>
/// V2-017 and V2-018. The checklist reads the required types and the upload adds a pending version
/// of a type the checklist asks for. An approved version is replaced only with a reason.
/// </summary>
public interface ICandidateDocumentDirectory
{
    Task<CandidateDocumentChecklist> ChecklistAsync(
        Guid candidateId, CancellationToken cancellationToken);

    /// <summary>V2-020. The checklist of the candidate behind an application, for the finalist and contract gates.</summary>
    Task<CandidateDocumentChecklist> ChecklistForApplicationAsync(
        Guid applicationId, CancellationToken cancellationToken);

    Task<CandidateDocumentView> UploadAsync(
        Guid candidateId,
        Guid documentTypeId,
        Stream content,
        string? fileName,
        string? mime,
        string? reason,
        Guid? uploadedBy,
        CancellationToken cancellationToken);

    Task<CandidateDocumentView> ReviewAsync(
        Guid candidateId,
        Guid documentId,
        bool approve,
        string? reason,
        Guid reviewerId,
        CancellationToken cancellationToken);

    /// <summary>V2-028. Queues the missing-documents notice inside its own tenant transaction.</summary>
    Task NotifyMissingAsync(Guid candidateId, CancellationToken cancellationToken);
}

public sealed class ReadCandidateDocumentsHandler(ICandidateDocumentDirectory documents)
{
    public Task<CandidateDocumentChecklist> HandleAsync(
        Guid candidateId, CancellationToken cancellationToken) =>
        documents.ChecklistAsync(candidateId, cancellationToken);
}

public sealed class ReviewCandidateDocumentHandler(ICandidateDocumentDirectory documents)
{
    public Task<CandidateDocumentView> HandleAsync(
        Guid candidateId,
        Guid documentId,
        bool approve,
        string? reason,
        Guid reviewerId,
        CancellationToken cancellationToken) =>
        documents.ReviewAsync(candidateId, documentId, approve, reason, reviewerId, cancellationToken);
}

/// <summary>V2-023. The portal reads the checklist of its own candidate before uploading a type.</summary>
public sealed class ReadPortalDocumentsHandler(ICandidateDocumentDirectory documents)
{
    public Task<CandidateDocumentChecklist> HandleAsync(
        Guid candidateId, CancellationToken cancellationToken) =>
        documents.ChecklistAsync(candidateId, cancellationToken);
}

/// <summary>
/// V2-020. The one gate the finalist validation and the contract call: every required type of the
/// candidate record has to be approved. The message names each blocked type so the person knows
/// what to fix instead of only that something is missing.
/// </summary>
public static class CandidateDocumentGate
{
    public static void EnsureComplete(CandidateDocumentChecklist checklist)
    {
        var blocked = checklist.Items
            .Where(item => item.Required && item.Status != "approved")
            .ToList();

        if (blocked.Count == 0)
        {
            return;
        }

        var names = blocked.Select(item => item.Status switch
        {
            "rejected" => item.Reason is { Length: > 0 }
                ? $"{item.Name} (rejected: {item.Reason})"
                : $"{item.Name} (rejected)",
            "pending" => $"{item.Name} (pending review)",
            _ => $"{item.Name} (missing)",
        });

        throw new DomainException(
            ErrorCodes.CandidateDocumentsIncomplete,
            $"The candidate record is missing or has rejected: {string.Join("; ", names)}.",
            field: "documents");
    }
}

public sealed class UploadCandidateDocumentHandler(ICandidateDocumentDirectory documents)
{
    public Task<CandidateDocumentView> HandleAsync(
        Guid candidateId,
        Guid documentTypeId,
        Stream content,
        string? fileName,
        string? mime,
        string? reason,
        Guid? uploadedBy,
        CancellationToken cancellationToken) =>
        documents.UploadAsync(
            candidateId, documentTypeId, content, fileName, mime, reason, uploadedBy, cancellationToken);
}
