using Cantera.Domain.Common;

namespace Cantera.Application.Storage;

/// <summary>
/// CVS-05 and CVS-06. What came back from a successful <see cref="IStorage.PutAsync"/>: the identity
/// of the content, where it was written and what to call it. The hash is the key, so the caller
/// stores this and never has to guess a path.
/// </summary>
public sealed record StoredBlob(string StorageKey, string Sha256, long SizeBytes, string Mime, string OriginalName);

/// <summary>
/// CVS-05. The one door to the bytes. The local adapter serves a single-tenant install and an S3
/// adapter passes the same contract, so no use case knows where a file lives.
/// </summary>
public interface IStorage
{
    /// <summary>
    /// Validates the content, names it by its SHA-256 and writes it once. The same bytes twice
    /// return the same key and leave one file on disk.
    /// </summary>
    Task<StoredBlob> PutAsync(Stream content, string originalName, string mime, CancellationToken cancellationToken = default);

    Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default);

    Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default);
}

/// <summary>
/// CVS-06. The rules a CV must pass before it is accepted, kept apart from the adapter so a test
/// can state them without touching a disk. A refusal is <c>FILE_REJECTED</c> with the reason in the
/// message; the reason is the same code for every no, because the client acts the same way.
/// </summary>
public static class FileRules
{
    /// <summary>15 MB, the ceiling the schema also enforces on <c>stored_file.size_bytes</c>.</summary>
    public const long MaxBytes = 15_728_640;

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.Ordinal)
    {
        ".pdf",
        ".docx",
        ".odt",
    };

    private static readonly HashSet<string> ForbiddenExtensions = new(StringComparer.Ordinal)
    {
        ".exe", ".dll", ".com", ".bat", ".cmd", ".scr", ".msi", ".jar", ".ps1", ".sh", ".lnk", ".vbs", ".js",
    };

    public static void Validate(string originalName, ReadOnlySpan<byte> content)
    {
        var extension = Path.GetExtension(originalName).ToLowerInvariant();

        if (content.Length == 0)
        {
            throw Rejected("The file is empty.");
        }

        if (ForbiddenExtensions.Contains(extension) || StartsWithExecutableHeader(content))
        {
            throw Rejected("The file is an executable, not a CV.");
        }

        if (content.Length > MaxBytes)
        {
            throw Rejected("The file is larger than 15 MB.");
        }

        if (!AllowedExtensions.Contains(extension))
        {
            throw Rejected($"'{extension}' is not an accepted CV. Use PDF, DOCX or ODT.");
        }

        if (IsEncryptedArchive(content))
        {
            throw Rejected("The file is a password-protected archive.");
        }

        if (extension == ".pdf" && content.IndexOf("/Encrypt"u8) >= 0)
        {
            throw Rejected("The file is a password-protected PDF.");
        }
    }

    private static bool StartsWithExecutableHeader(ReadOnlySpan<byte> content) =>
        content.Length >= 2 && content[0] == (byte)'M' && content[1] == (byte)'Z';

    /// <summary>
    /// A ZIP (which is what DOCX and ODT are) carries the encryption bit in the flags of its first
    /// local header. An archive written with a password sets it; a normal document does not.
    /// </summary>
    private static bool IsEncryptedArchive(ReadOnlySpan<byte> content) =>
        content.Length >= 8
        && content[0] == (byte)'P' && content[1] == (byte)'K'
        && content[2] == 3 && content[3] == 4
        && (content[6] & 0x01) != 0;

    private static DomainException Rejected(string reason) =>
        new(ErrorCodes.FileRejected, reason, field: "file");
}
