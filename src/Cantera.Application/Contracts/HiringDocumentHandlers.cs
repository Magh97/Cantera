using Cantera.Application.Abstractions;
using Cantera.Application.Storage;
using Cantera.Domain.Common;

namespace Cantera.Application.Contracts;

/// <summary>CTR-02. One hiring document as the upload answers: type, version and file.</summary>
public sealed record HiringDocumentView(
    Guid Id,
    Guid DocumentTypeId,
    string DocumentTypeName,
    short Version,
    Guid FileId,
    string FileName,
    long SizeBytes,
    DateTimeOffset UploadedAt);

public interface IHiringDocumentDirectory
{
    Task<HiringDocumentView> AddAsync(
        Guid applicationId,
        Guid documentTypeId,
        StoredBlob blob,
        Guid uploadedBy,
        CancellationToken cancellationToken);
}

/// <summary>
/// T-093 and CTR-02. The file goes through the same storage rules as a CV and then becomes version
/// n+1 of its type. The type has to be one the vacancy's template asks for: a document nobody asked
/// for is a file the contract will never read.
/// </summary>
public sealed class UploadHiringDocumentHandler(
    IHiringDocumentDirectory documents,
    IStorage storage,
    IAuditContext auditContext)
{
    public async Task<HiringDocumentView> HandleAsync(
        Guid applicationId,
        Guid documentTypeId,
        Stream content,
        string? fileName,
        string? mime,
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

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("An upload has an actor; the endpoint is not guarded.");

        var blob = await storage.PutAsync(
            content,
            fileName,
            string.IsNullOrWhiteSpace(mime) ? "application/octet-stream" : mime,
            cancellationToken);

        return await documents.AddAsync(applicationId, documentTypeId, blob, actorId, cancellationToken);
    }
}
