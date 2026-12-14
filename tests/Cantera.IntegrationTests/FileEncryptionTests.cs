using System.Security.Cryptography;
using System.Text;
using Cantera.Application.Abstractions;
using Cantera.Infrastructure.Storage;

namespace Cantera.IntegrationTests;

/// <summary>
/// S-01. Files are encrypted at rest with a tenant-derived key, authenticated with the storage key,
/// and a file written before encryption existed stays readable.
/// </summary>
public sealed class FileEncryptionTests : IDisposable
{
    private const string MasterKey = "file-encryption-test-master-key-0123456789";
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"cantera-crypto-{Guid.NewGuid():N}");

    [Fact]
    public async Task A_stored_pdf_is_not_plaintext_on_disk_and_reads_back_unchanged()
    {
        var cipher = new AesFileCipher(MasterKey);
        var storage = new LocalFileStorage(_root, new Tenant(_tenantId), cipher: cipher);
        var plaintext = Encoding.ASCII.GetBytes("%PDF-1.4\nContenido confidencial del candidato\n%%EOF");

        var blob = await storage.PutAsync(new MemoryStream(plaintext), "cv.pdf", "application/pdf");

        var path = Path.Combine(_root, blob.StorageKey.Replace('/', Path.DirectorySeparatorChar));
        var onDisk = await File.ReadAllBytesAsync(path);

        Assert.StartsWith("CTF1", Encoding.ASCII.GetString(onDisk, 0, 4));
        Assert.DoesNotContain("confidencial", Encoding.ASCII.GetString(onDisk), StringComparison.Ordinal);

        await using var stream = await storage.OpenReadAsync(blob.StorageKey);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        Assert.Equal(plaintext, copy.ToArray());
    }

    [Fact]
    public void A_file_cannot_be_opened_under_another_tenant_or_storage_key()
    {
        var cipher = new AesFileCipher(MasterKey);
        var plaintext = Encoding.ASCII.GetBytes("%PDF-1.4 secret");
        var encrypted = cipher.Protect(plaintext, "tenants/a/sha256/aa/abcd", _tenantId);

        Assert.Throws<CryptographicException>(() =>
            cipher.Reveal(encrypted, "tenants/b/sha256/aa/abcd", _tenantId));
        Assert.Throws<CryptographicException>(() =>
            cipher.Reveal(encrypted, "tenants/a/sha256/aa/abcd", Guid.NewGuid()));
    }

    [Fact]
    public void A_previous_key_still_opens_a_file_after_rotation()
    {
        var oldCipher = new AesFileCipher(MasterKey);
        var plaintext = Encoding.ASCII.GetBytes("%PDF-1.4 legacy key");
        var encrypted = oldCipher.Protect(plaintext, "key", _tenantId);

        var rotated = new AesFileCipher("new-master-key-that-is-long-enough-0123456789", [MasterKey]);

        Assert.Equal(plaintext, rotated.Reveal(encrypted, "key", _tenantId));
    }

    [Fact]
    public async Task A_legacy_plaintext_file_remains_readable()
    {
        var cipher = new AesFileCipher(MasterKey);
        var storage = new LocalFileStorage(_root, new Tenant(_tenantId), cipher: cipher);
        var plaintext = Encoding.ASCII.GetBytes("%PDF-1.4 legacy plaintext");
        var hash = Convert.ToHexString(SHA256.HashData(plaintext)).ToLowerInvariant();
        var key = $"tenants/{_tenantId:N}/sha256/{hash[..2]}/{hash}";
        var path = Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, plaintext);

        await using var stream = await storage.OpenReadAsync(key);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);

        Assert.Equal(plaintext, copy.ToArray());
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private readonly Guid _tenantId = Guid.NewGuid();

    private sealed class Tenant(Guid tenantId) : ICurrentTenant
    {
        public Guid? TenantId { get; } = tenantId;
    }
}
