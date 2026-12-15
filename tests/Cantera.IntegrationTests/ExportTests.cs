using System.IO.Compression;
using System.Text.Json;
using Cantera.Domain.Candidates;
using Cantera.Infrastructure.Exports;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Cantera.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-115 and SYS-08. The zip carries the three CSVs, the file it can read and a manifest whose
/// counts are the rows those CSVs have; a file whose bytes are gone is left out of both.
/// </summary>
public sealed class ExportTests : IClassFixture<PostgresFixture>, IDisposable
{
    private readonly PostgresFixture _fixture;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"cantera-export-{Guid.NewGuid():N}");

    public ExportTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_zip_carries_the_three_csvs_the_file_and_the_manifest()
    {
        var storage = new LocalFileStorage(_root);
        var sha = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var key = $"exports/{sha}";
        var path = Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "contenido exportado", CancellationToken.None);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Reports.Id);

            db.StoredFiles.Add(new StoredFile
            {
                TenantId = _fixture.Reports.Id,
                StorageKey = key,
                Sha256 = sha,
                SizeBytes = 18,
                Mime = "text/plain",
                OriginalName = "exportado.txt",
            });

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Reports.Id);

        await using var context = _fixture.CreateContext();
        var export = await new EfTenantExport(
                context, tenant, storage, _fixture.Clock, new AesSecretProtector(PostgresFixture.SigningKey))
            .CreateAsync(CancellationToken.None);

        using var archive = new ZipArchive(new MemoryStream(export.Content), ZipArchiveMode.Read);

        Assert.NotNull(archive.GetEntry("candidates.csv"));
        Assert.NotNull(archive.GetEntry("applications.csv"));
        Assert.NotNull(archive.GetEntry("contracts.csv"));
        Assert.NotNull(archive.GetEntry("manifest.json"));
        Assert.NotNull(archive.GetEntry($"files/{sha}"));

        var manifest = JsonDocument.Parse(Read(archive, "manifest.json")).RootElement;

        Assert.Equal(LineCount(Read(archive, "candidates.csv")), manifest.GetProperty("candidates").GetInt32());
        Assert.Equal(LineCount(Read(archive, "applications.csv")), manifest.GetProperty("applications").GetInt32());
        Assert.Equal(LineCount(Read(archive, "contracts.csv")), manifest.GetProperty("contracts").GetInt32());
        Assert.Equal(
            manifest.GetProperty("files").GetArrayLength(),
            archive.Entries.Count(entry => entry.FullName.StartsWith("files/", StringComparison.Ordinal)));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static string Read(ZipArchive archive, string name)
    {
        var entry = archive.GetEntry(name) ?? throw new InvalidOperationException($"Missing {name}.");
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    private static int LineCount(string csv) =>
        csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length - 1;
}
