using System.Text.Json;
using Cantera.Application.Audit;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// G4. The daily audit digest is written outside the database, signed with the key ring, chained
/// to the previous day and idempotent: running the pass again leaves the file untouched.
/// </summary>
public sealed class AuditDigestTests : IClassFixture<PostgresFixture>, IDisposable
{
    private readonly PostgresFixture _fixture;
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"cantera-digest-{Guid.NewGuid():N}");

    public AuditDigestTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_daily_digest_is_signed_chained_and_idempotent()
    {
        var day = new DateOnly(2030, 3, 9);
        _fixture.Clock.UtcNow = new DateTimeOffset(2030, 3, 10, 12, 0, 0, TimeSpan.Zero);

        await SeedAuditAsync(_fixture.Login.Id, new DateTimeOffset(2030, 3, 9, 1, 0, 0, TimeSpan.Zero), "first");
        await SeedAuditAsync(_fixture.Login.Id, new DateTimeOffset(2030, 3, 9, 23, 59, 59, TimeSpan.Zero), "second");
        await SeedAuditAsync(_fixture.Login.Id, new DateTimeOffset(2030, 3, 10, 0, 0, 0, TimeSpan.Zero), "today");

        var first = await RunAsync(_fixture.Login.Id);

        Assert.True(first.Created);
        Assert.Equal(day, first.Date);
        Assert.Equal(2, first.EntryCount);

        var expectedPath = Path.Combine(
            _root, ".audit-digests", _fixture.Login.Id.ToString("N"), "2030-03-09.json");
        Assert.Equal(expectedPath, first.FilePath);
        Assert.True(File.Exists(expectedPath));

        var text = await File.ReadAllTextAsync(expectedPath);
        var firstHash = ReadChainHash(text);

        Assert.Equal(64, firstHash.Length);
        AssertSignature(text);

        var second = await RunAsync(_fixture.Login.Id);

        Assert.False(second.Created);
        Assert.Equal(text, await File.ReadAllTextAsync(expectedPath));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(expectedPath)!));

        // Next closed day: one row, chained to the previous digest.
        _fixture.Clock.UtcNow = new DateTimeOffset(2030, 3, 11, 9, 0, 0, TimeSpan.Zero);
        await SeedAuditAsync(_fixture.Login.Id, new DateTimeOffset(2030, 3, 10, 8, 0, 0, TimeSpan.Zero), "next");

        var next = await RunAsync(_fixture.Login.Id);

        Assert.True(next.Created);
        Assert.Equal(new DateOnly(2030, 3, 10), next.Date);
        // The midnight row seeded for the first day belongs to this day, hence two.
        Assert.Equal(2, next.EntryCount);

        var nextText = await File.ReadAllTextAsync(next.FilePath);
        Assert.Equal(firstHash, ReadPreviousChainHash(nextText));
        AssertSignature(nextText);
        Assert.Equal(text, await File.ReadAllTextAsync(expectedPath));
    }

    [Fact]
    public async Task Missing_days_are_written_in_order_with_the_chain_intact()
    {
        _fixture.Clock.UtcNow = new DateTimeOffset(2031, 3, 10, 12, 0, 0, TimeSpan.Zero);
        await SeedAuditAsync(_fixture.Globex.Id, new DateTimeOffset(2031, 3, 9, 7, 0, 0, TimeSpan.Zero), "seed");

        var seed = await RunAsync(_fixture.Globex.Id);
        Assert.True(seed.Created);
        var seedHash = ReadChainHash(await File.ReadAllTextAsync(seed.FilePath));

        // The worker was down for three days; two of the missed days have rows and one is empty.
        _fixture.Clock.UtcNow = new DateTimeOffset(2031, 3, 14, 12, 0, 0, TimeSpan.Zero);
        await SeedAuditAsync(_fixture.Globex.Id, new DateTimeOffset(2031, 3, 10, 10, 0, 0, TimeSpan.Zero), "d10");
        await SeedAuditAsync(_fixture.Globex.Id, new DateTimeOffset(2031, 3, 12, 10, 0, 0, TimeSpan.Zero), "d12");
        await SeedAuditAsync(_fixture.Globex.Id, new DateTimeOffset(2031, 3, 13, 10, 0, 0, TimeSpan.Zero), "d13");

        var caughtUp = await RunAsync(_fixture.Globex.Id);

        Assert.True(caughtUp.Created);
        Assert.Equal(new DateOnly(2031, 3, 13), caughtUp.Date);
        Assert.Equal(1, caughtUp.EntryCount);

        var directory = Path.Combine(_root, ".audit-digests", _fixture.Globex.Id.ToString("N"));
        var previous = seedHash;
        var counts = new Dictionary<string, int>
        {
            ["2031-03-10"] = 1,
            ["2031-03-11"] = 0,
            ["2031-03-12"] = 1,
            ["2031-03-13"] = 1,
        };

        foreach (var (date, count) in counts)
        {
            var path = Path.Combine(directory, $"{date}.json");
            Assert.True(File.Exists(path), path);
            var text = await File.ReadAllTextAsync(path);
            Assert.Equal(previous, ReadPreviousChainHash(text));

            using var document = JsonDocument.Parse(text);
            Assert.Equal(count, document.RootElement.GetProperty("entryCount").GetInt32());
            AssertSignature(text);

            previous = ReadChainHash(text);
        }

        Assert.False((await RunAsync(_fixture.Globex.Id)).Created);
    }

    [Fact]
    public async Task Tampering_with_a_digest_is_refused_before_it_can_be_chained()
    {
        _fixture.Clock.UtcNow = new DateTimeOffset(2032, 5, 2, 12, 0, 0, TimeSpan.Zero);
        await SeedAuditAsync(_fixture.Reports.Id, new DateTimeOffset(2032, 5, 1, 9, 0, 0, TimeSpan.Zero), "tamper");

        var written = await RunAsync(_fixture.Reports.Id);
        Assert.True(written.Created);

        var text = await File.ReadAllTextAsync(written.FilePath);
        var tampered = System.Text.Json.Nodes.JsonNode.Parse(text)!;
        tampered["entryCount"] = 2;
        await File.WriteAllTextAsync(written.FilePath, tampered.ToJsonString());

        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(_fixture.Reports.Id));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private async Task<AuditDigestResult> RunAsync(Guid tenantId)
    {
        await using var db = _fixture.CreateContext();
        var tenant = new CurrentTenant();
        tenant.Bind(tenantId);
        var signer = new HmacAuditDigestSigner(PostgresFixture.SigningKey);
        var job = new EfAuditDigestJob(db, tenant, _fixture.Clock, signer, _root);

        return await job.RunAsync(CancellationToken.None);
    }

    private async Task SeedAuditAsync(Guid tenantId, DateTimeOffset occurredAt, string action)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();

        await using var command = new NpgsqlCommand("""
            insert into audit_log (id, tenant_id, entity, action, correlation_id, occurred_at)
            values (gen_random_uuid(), @tenant, 'digest.probe', @action, gen_random_uuid(), @occurred)
            """, connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("action", action);
        command.Parameters.AddWithValue("occurred", occurredAt);
        await command.ExecuteNonQueryAsync();
    }

    private static void AssertSignature(string text)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        var payload = string.Join("\n",
        [
            $"version={root.GetProperty("version").GetInt32()}",
            $"tenantId={root.GetProperty("tenantId").GetString()}",
            $"date={root.GetProperty("date").GetString()}",
            $"from={root.GetProperty("from").GetString()}",
            $"to={root.GetProperty("to").GetString()}",
            $"entryCount={root.GetProperty("entryCount").GetInt32()}",
            $"previousChainHash={root.GetProperty("previousChainHash").GetString() ?? "-"}",
            $"chainHash={root.GetProperty("chainHash").GetString()}",
        ]);
        var signature = root.GetProperty("signature").GetString();
        var signer = new HmacAuditDigestSigner(PostgresFixture.SigningKey);

        Assert.True(signer.Verify(payload, signature!));
        Assert.False(signer.Verify(payload + "x", signature!));
    }

    private static string ReadChainHash(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.GetProperty("chainHash").GetString()!;
    }

    private static string? ReadPreviousChainHash(string text)
    {
        using var document = JsonDocument.Parse(text);
        var value = document.RootElement.GetProperty("previousChainHash");
        return value.ValueKind == JsonValueKind.Null ? null : value.GetString();
    }
}
