using System.IO.Compression;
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

    /// <summary>V2-016. Writes a photo with its own rules: JPEG or PNG, five megabytes and a decoded size.</summary>
    Task<StoredBlob> PutPhotoAsync(Stream content, string originalName, CancellationToken cancellationToken = default);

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

    private const string PdfMime = "application/pdf";
    private const string DocxMime = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    private const string OdtMime = "application/vnd.oasis.opendocument.text";

    /// <summary>
    /// S-12. Validates the bytes and returns the MIME detected from them, so the caller stores that
    /// value and never the Content-Type the client claimed.
    /// </summary>
    public static string Validate(string originalName, ReadOnlySpan<byte> content)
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

        // V2-018. The extension is a claim; the bytes are the file. A PDF starts with %PDF and a
        // DOCX or ODT is a ZIP.
        var isPdf = content.Length >= 4
            && content[0] == (byte)'%' && content[1] == (byte)'P' && content[2] == (byte)'D' && content[3] == (byte)'F';
        var isZip = content.Length >= 4
            && content[0] == (byte)'P' && content[1] == (byte)'K' && content[2] == 3 && content[3] == 4;

        if (extension == ".pdf" && !isPdf)
        {
            throw Rejected("The file says PDF but its content is not a PDF.");
        }

        if (extension is ".docx" or ".odt" && !isZip)
        {
            throw Rejected("The file says Word or OpenDocument but its content is not a ZIP document.");
        }

        if (IsEncryptedArchive(content))
        {
            throw Rejected("The file is a password-protected archive.");
        }

        if (extension == ".pdf")
        {
            if (content.IndexOf("/Encrypt"u8) >= 0)
            {
                throw Rejected("The file is a password-protected PDF.");
            }

            return PdfMime;
        }

        var detected = DetectZipDocument(content);
        var expected = extension == ".docx" ? DocxMime : OdtMime;

        if (!string.Equals(detected, expected, StringComparison.Ordinal))
        {
            throw Rejected(extension == ".docx"
                ? "The file says Word but its content is not a Word document."
                : "The file says OpenDocument but its content is not an OpenDocument document.");
        }

        return detected;
    }

    private static string DetectZipDocument(ReadOnlySpan<byte> content)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(content.ToArray()), ZipArchiveMode.Read);
            var names = archive.Entries.Select(entry => entry.FullName).ToList();

            if (names.Any(name => name.Equals("mimetype", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)))
            {
                return OdtMime;
            }

            if (names.Any(name => name.Equals("[Content_Types].xml", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("word/", StringComparison.OrdinalIgnoreCase)))
            {
                return DocxMime;
            }
        }
        catch (InvalidDataException)
        {
            throw Rejected("The ZIP document cannot be read.");
        }

        throw Rejected("The package is not a Word or OpenDocument file.");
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

/// <summary>
/// V2-016. A photo is not a CV: JPEG or PNG, five megabytes, and the header has to decode into a
/// width and a height inside the accepted range. The type comes from the bytes, never from what the
/// client says the file is.
/// </summary>
public static class PhotoRules
{
    public const long MaxBytes = 5 * 1024 * 1024;
    public const int MaxSide = 8_000;

    /// <summary>Validates and returns the detected MIME so the stored row does not repeat the claim.</summary>
    public static string Validate(ReadOnlySpan<byte> content)
    {
        if (content.Length == 0)
        {
            throw Rejected("The photo is empty.");
        }

        if (content.Length > MaxBytes)
        {
            throw Rejected("The photo is larger than 5 MB.");
        }

        var (mime, width, height) = Detect(content);

        if (width <= 0 || height <= 0)
        {
            throw Rejected("The photo does not decode into an image.");
        }

        if (width > MaxSide || height > MaxSide)
        {
            throw Rejected($"The photo sides are at most {MaxSide} pixels.");
        }

        return mime;
    }

    private static (string Mime, int Width, int Height) Detect(ReadOnlySpan<byte> content)
    {
        if (content.Length >= 24
            && content[0] == 0x89 && content[1] == 0x50 && content[2] == 0x4E && content[3] == 0x47
            && content[12] == (byte)'I' && content[13] == (byte)'H' && content[14] == (byte)'D'
            && content[15] == (byte)'R')
        {
            var width = (content[16] << 24) | (content[17] << 16) | (content[18] << 8) | content[19];
            var height = (content[20] << 24) | (content[21] << 16) | (content[22] << 8) | content[23];
            return ("image/png", width, height);
        }

        if (content.Length >= 4 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF)
        {
            var size = JpegSize(content);

            if (size is { } found)
            {
                return ("image/jpeg", found.Width, found.Height);
            }
        }

        throw Rejected("The photo is not a JPEG or PNG image.");
    }

    private static (int Width, int Height)? JpegSize(ReadOnlySpan<byte> content)
    {
        var index = 2;

        while (index + 3 < content.Length)
        {
            if (content[index] != 0xFF)
            {
                index++;
                continue;
            }

            var marker = content[index + 1];

            if (marker == 0xD8 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
            {
                index += 2;
                continue;
            }

            if (marker == 0xD9)
            {
                return null;
            }

            var length = (content[index + 2] << 8) | content[index + 3];

            if (length < 2)
            {
                return null;
            }

            var isStartOfFrame = marker is >= 0xC0 and <= 0xC3
                or >= 0xC5 and <= 0xC7
                or >= 0xC9 and <= 0xCB
                or >= 0xCD and <= 0xCF;

            if (isStartOfFrame && index + 8 < content.Length)
            {
                var height = (content[index + 5] << 8) | content[index + 6];
                var width = (content[index + 7] << 8) | content[index + 8];
                return (width, height);
            }

            index += 2 + length;
        }

        return null;
    }

    private static DomainException Rejected(string reason) =>
        new(ErrorCodes.FileRejected, reason, field: "file");
}
