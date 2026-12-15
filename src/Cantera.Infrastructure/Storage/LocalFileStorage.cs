using System.Security.Cryptography;
using Cantera.Application.Abstractions;
using Cantera.Application.Storage;

namespace Cantera.Infrastructure.Storage;

/// <summary>
/// CVS-05 and TEN-07. Files live under one configured root, never inside the web root, and their
/// name is their hash. A tenant-bound adapter writes under <c>tenants/&lt;id&gt;/</c>, so two
/// installations' bytes with the same hash are two files; an adapter without a tenant keeps the
/// flat single-tenant layout and still reads the keys it wrote before the hosted mode.
/// </summary>
public sealed class LocalFileStorage : IStorage
{
    private const int CopyBuffer = 81_920;

    private readonly string _root;
    private readonly ICurrentTenant? _tenant;
    private readonly IStorageQuota? _quota;
    private readonly IFileCipher? _cipher;
    private readonly IUploadScanner _scanner;

    public LocalFileStorage(
        string? root,
        ICurrentTenant? tenant = null,
        IStorageQuota? quota = null,
        IFileCipher? cipher = null,
        IUploadScanner? scanner = null)
    {
        _tenant = tenant;
        _quota = quota;
        _cipher = cipher;
        _scanner = scanner ?? new NoOpUploadScanner();
        _root = Path.GetFullPath(
            string.IsNullOrWhiteSpace(root)
                ? Path.Combine(AppContext.BaseDirectory, "storage")
                : root);
    }

    /// <summary>The resolved root, for the one place that might want to log it.</summary>
    public string Root => _root;

    public async Task<StoredBlob> PutAsync(
        Stream content,
        string originalName,
        string mime,
        CancellationToken cancellationToken = default)
    {
        var bytes = await ReadWithinLimitAsync(content, FileRules.MaxBytes, cancellationToken);

        // S-12. The MIME comes from the bytes, never from the Content-Type the client sent.
        var detectedMime = FileRules.Validate(originalName, bytes);
        _ = mime;

        // G1. A configured scanner runs before any byte reaches the disk.
        await _scanner.ScanAsync(bytes, originalName, cancellationToken);

        return await WriteAsync(bytes, originalName, detectedMime, cancellationToken);
    }

    public async Task<StoredBlob> PutPhotoAsync(
        Stream content,
        string originalName,
        CancellationToken cancellationToken = default)
    {
        var bytes = await ReadWithinLimitAsync(content, PhotoRules.MaxBytes, cancellationToken);
        var mime = PhotoRules.Validate(bytes);

        await _scanner.ScanAsync(bytes, originalName, cancellationToken);

        return await WriteAsync(bytes, originalName, mime, cancellationToken);
    }

    private async Task<StoredBlob> WriteAsync(
        byte[] bytes,
        string originalName,
        string mime,
        CancellationToken cancellationToken)
    {
        var sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        if (_quota is not null)
        {
            await _quota.EnsureCanStoreAsync(bytes.LongLength, sha256, cancellationToken);
        }

        var key = $"{Prefix()}sha256/{sha256[..2]}/{sha256}";
        var path = Resolve(key);

        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            // Write beside the target and move into place: a half-written file is never readable
            // under its final name, and two writers of the same bytes settle on one of them.
            var payload = _cipher is null ? bytes : _cipher.Protect(bytes, key, _tenant?.TenantId);
            var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(temporary, payload, cancellationToken);

            try
            {
                File.Move(temporary, path);
            }
            catch (IOException) when (File.Exists(path))
            {
                File.Delete(temporary);
            }
        }

        return new StoredBlob(
            key,
            sha256,
            bytes.LongLength,
            mime,
            Path.GetFileName(originalName));
    }

    public async Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var path = Resolve(storageKey);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("The stored file does not exist.", storageKey);
        }

        var stored = await File.ReadAllBytesAsync(path, cancellationToken);

        // S-01. Files are encrypted at rest; a file written before the encryption existed has no
        // CTF1 magic and is returned as it is by the cipher.
        var bytes = _cipher is null ? stored : _cipher.Reveal(stored, storageKey, _tenant?.TenantId);

        return new MemoryStream(bytes, writable: false);
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var path = Resolve(storageKey);

        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Reads at most the ceiling plus one byte. One byte past the ceiling is enough to refuse the
    /// file, and reading no further keeps a hostile upload from deciding how much memory it gets.
    /// </summary>
    private static async Task<byte[]> ReadWithinLimitAsync(
        Stream content, long limit, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[CopyBuffer];
        int read;

        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            buffer.Write(chunk, 0, read);

            if (buffer.Length > limit)
            {
                break;
            }
        }

        return buffer.ToArray();
    }

    private string Prefix() =>
        _tenant?.TenantId is { } tenantId ? $"tenants/{tenantId:N}/" : string.Empty;

    private string Resolve(string storageKey)
    {
        var relative = storageKey.Replace('/', Path.DirectorySeparatorChar);
        var path = Path.GetFullPath(Path.Combine(_root, relative));

        var prefix = _root.EndsWith(Path.DirectorySeparatorChar)
            ? _root
            : _root + Path.DirectorySeparatorChar;

        if (!path.StartsWith(prefix, StringComparison.Ordinal) && path != _root)
        {
            throw new ArgumentException("The storage key resolves outside the storage root.", nameof(storageKey));
        }

        return path;
    }
}
