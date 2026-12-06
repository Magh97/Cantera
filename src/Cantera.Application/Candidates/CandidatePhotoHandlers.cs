namespace Cantera.Application.Candidates;

/// <summary>V2-016. The current photo of the record.</summary>
public sealed record CandidatePhotoView(
    Guid FileId,
    string Mime,
    string FileName,
    long SizeBytes,
    DateTimeOffset UpdatedAt);

/// <summary>V2-016. The bytes and the type to stream back.</summary>
public sealed record CandidatePhotoContent(Stream Content, string Mime, string FileName);

/// <summary>
/// V2-016. One photo per candidate. The upload validates the bytes with the photo rules, stores them
/// through the same storage adapter as every other file and points the profile at the new row; the
/// previous file stays without a link. The portal and RH reach the same use case with a different
/// reader.
/// </summary>
public interface ICandidatePhotoDirectory
{
    Task<CandidatePhotoView> SaveAsync(
        Guid candidateId,
        Stream content,
        string? fileName,
        Guid? uploadedBy,
        CancellationToken cancellationToken);

    Task<CandidatePhotoView?> GetAsync(Guid candidateId, CancellationToken cancellationToken);

    Task<CandidatePhotoContent?> OpenAsync(Guid candidateId, CancellationToken cancellationToken);
}

public sealed class UploadCandidatePhotoHandler(ICandidatePhotoDirectory photos)
{
    public Task<CandidatePhotoView> HandleAsync(
        Guid candidateId,
        Stream content,
        string? fileName,
        Guid? uploadedBy,
        CancellationToken cancellationToken) =>
        photos.SaveAsync(candidateId, content, fileName, uploadedBy, cancellationToken);
}

public sealed class ReadCandidatePhotoHandler(ICandidatePhotoDirectory photos)
{
    public Task<CandidatePhotoView?> HandleAsync(Guid candidateId, CancellationToken cancellationToken) =>
        photos.GetAsync(candidateId, cancellationToken);

    public Task<CandidatePhotoContent?> OpenAsync(Guid candidateId, CancellationToken cancellationToken) =>
        photos.OpenAsync(candidateId, cancellationToken);
}
