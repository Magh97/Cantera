using System.Text;
using Cantera.Application.Storage;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Storage;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-052 and CVS-05. The local adapter with a real directory: the same bytes twice are one file and
/// one key, what was written can be read back, what was deleted is gone, and the rules still refuse
/// through the adapter that wraps them.
/// </summary>
public sealed class StorageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"cantera-storage-{Guid.NewGuid():N}");

    private LocalFileStorage Storage => new(_root);

    [Fact]
    public async Task The_same_content_twice_is_one_file_and_one_key()
    {
        var storage = Storage;
        var content = Encoding.ASCII.GetBytes("%PDF-1.7 el mismo curriculum");

        var first = await storage.PutAsync(new MemoryStream(content), "cv.pdf", "application/pdf");
        var second = await storage.PutAsync(new MemoryStream(content), "otro-nombre.pdf", "application/pdf");

        Assert.Equal(first.StorageKey, second.StorageKey);
        Assert.Equal(first.Sha256, second.Sha256);
        Assert.Equal(64, first.Sha256.Length);
        Assert.Equal(content.LongLength, first.SizeBytes);
        Assert.Equal("otro-nombre.pdf", second.OriginalName);

        var files = Directory.GetFiles(_root, "*", SearchOption.AllDirectories);
        Assert.Single(files);
    }

    [Fact]
    public async Task What_was_written_can_be_read_back_and_deleted()
    {
        var storage = Storage;
        var content = Encoding.ASCII.GetBytes("%PDF-1.7 contenido legible");

        var stored = await storage.PutAsync(new MemoryStream(content), "cv.pdf", "application/pdf");

        await using (var stream = await storage.OpenReadAsync(stored.StorageKey))
        using (var buffer = new MemoryStream())
        {
            await stream.CopyToAsync(buffer);
            Assert.Equal(content, buffer.ToArray());
        }

        await storage.DeleteAsync(stored.StorageKey);
        Assert.Empty(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
        await Assert.ThrowsAsync<FileNotFoundException>(() => storage.OpenReadAsync(stored.StorageKey));
    }

    [Fact]
    public async Task A_tenant_bound_adapter_writes_under_the_tenant_prefix()
    {
        var tenantId = Guid.CreateVersion7();
        var storage = new LocalFileStorage(_root, new FixedTenant(tenantId));
        var content = Encoding.ASCII.GetBytes("%PDF-1.7 curriculum del tenant");

        var stored = await storage.PutAsync(new MemoryStream(content), "cv.pdf", "application/pdf");

        Assert.StartsWith($"tenants/{tenantId:N}/", stored.StorageKey, StringComparison.Ordinal);

        var files = Directory.GetFiles(_root, "*", SearchOption.AllDirectories);
        Assert.Single(files);
        Assert.Contains(tenantId.ToString("N"), files[0], StringComparison.OrdinalIgnoreCase);

        await using var stream = await storage.OpenReadAsync(stored.StorageKey);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        Assert.Equal(content, buffer.ToArray());
    }

    [Fact]
    public async Task The_adapter_refuses_an_executable_with_the_same_code()
    {
        var content = new byte[] { (byte)'M', (byte)'Z', 0x00, 0x00 };

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            Storage.PutAsync(new MemoryStream(content), "cv.pdf", "application/pdf"));

        Assert.Equal(ErrorCodes.FileRejected, refusal.Code);
        Assert.False(Directory.Exists(_root) && Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Length > 0);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class FixedTenant(Guid tenantId) : Cantera.Application.Abstractions.ICurrentTenant
    {
        public Guid? TenantId => tenantId;
    }
}
