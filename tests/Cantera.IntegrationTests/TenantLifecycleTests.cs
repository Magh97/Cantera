using System.IO.Compression;
using System.Net;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Cantera.Infrastructure;
using Cantera.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-132 and TEN-07. The platform exports a tenant with the same zip the administrator downloads,
/// then deletes it with its rows, host, audit and storage prefix. The other tenant keeps its rows and
/// its files, the deleted host stops resolving, and the command refuses a wrong confirmation or the
/// on-premise tenant.
/// </summary>
public sealed class TenantLifecycleTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public TenantLifecycleTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Export_then_delete_removes_one_tenant_and_leaves_the_other()
    {
        var storageRoot = Path.Combine(Path.GetTempPath(), $"cantera-lifecycle-{Guid.NewGuid():N}");
        var first = $"life{Guid.NewGuid().ToString("N")[..8]}";
        var second = $"life{Guid.NewGuid().ToString("N")[..8]}";
        var configuration = Configuration(storageRoot);

        try
        {
            var alpha = await ProvisionAsync(configuration, first, $"{first}.test.local");
            var beta = await ProvisionAsync(configuration, second, $"{second}.test.local");

            var firstPrefix = Path.Combine(storageRoot, alpha.StoragePrefix.Replace('/', Path.DirectorySeparatorChar));
            var secondPrefix = Path.Combine(storageRoot, beta.StoragePrefix.Replace('/', Path.DirectorySeparatorChar));
            await File.WriteAllTextAsync(Path.Combine(firstPrefix, "probe.txt"), "alpha");
            await File.WriteAllTextAsync(Path.Combine(secondPrefix, "probe.txt"), "beta");

            await using var db = _fixture.CreateContext();
            await using (var transaction = await db.BeginTenantTransactionAsync(alpha.TenantId))
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    insert into audit_log (id, tenant_id, entity, action, correlation_id)
                    values (gen_random_uuid(), {alpha.TenantId}, 'probe', 'insert', gen_random_uuid())
                    """);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    insert into candidate (id, tenant_id, full_name, email)
                    values (gen_random_uuid(), {alpha.TenantId}, 'Probe', 'probe@test.local')
                    """);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    insert into health_access_log (id, tenant_id, candidate_id, purpose, occurred_at)
                    select gen_random_uuid(), {alpha.TenantId}, id, 'probe', now()
                    from candidate where tenant_id = {alpha.TenantId}
                    """);
                await transaction.CommitAsync();
            }

            await using var provider = BuildProvider(configuration);
            await using var scope = provider.CreateAsyncScope();
            var lifecycle = scope.ServiceProvider.GetRequiredService<ITenantLifecycle>();

            var export = await lifecycle.ExportAsync(alpha.Slug, CancellationToken.None);
            using (var zip = new ZipArchive(new MemoryStream(export.Content), ZipArchiveMode.Read))
            {
                Assert.Contains(zip.Entries, entry => entry.FullName == "manifest.json");
                Assert.Contains(zip.Entries, entry => entry.FullName == "candidates.csv");
                Assert.Contains(zip.Entries, entry => entry.FullName == "applications.csv");
                Assert.Contains(zip.Entries, entry => entry.FullName == "contracts.csv");
            }

            var deletion = await lifecycle.DeleteAsync(alpha.Slug, alpha.Slug, CancellationToken.None);

            Assert.True(deletion.RowsDeleted > 0);
            Assert.Equal(alpha.Slug, deletion.Slug);
            Assert.False(Directory.Exists(firstPrefix));
            Assert.True(Directory.Exists(secondPrefix));
            Assert.True(File.Exists(Path.Combine(secondPrefix, "probe.txt")));
            Assert.True(File.Exists(deletion.LogPath));
            Assert.Contains(alpha.Slug, await File.ReadAllTextAsync(deletion.LogPath), StringComparison.Ordinal);

            var resolver = new EfTenantResolver(db, configuration);
            Assert.Null(await resolver.ResolveAsync($"{first}.test.local", CancellationToken.None));
            Assert.NotNull(await resolver.ResolveAsync($"{second}.test.local", CancellationToken.None));

            await using (var transaction = await db.BeginTenantTransactionAsync(beta.TenantId))
            {
                Assert.Equal(7, await db.Roles.CountAsync());
                Assert.True(await db.UserAccounts.AnyAsync(account => account.Email == $"{second}@test.local"));
                await transaction.CommitAsync();
            }

            using var factory = new CanteraApiFactory(_fixture, baseDomain: "test.local");
            using var client = factory.CreateClient();

            client.DefaultRequestHeaders.Host = $"{first}.test.local";
            var gone = await client.GetAsync("/api/v1/health/version", CancellationToken.None);
            Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);

            client.DefaultRequestHeaders.Host = $"{second}.test.local";
            var alive = await client.GetAsync("/api/v1/health/version", CancellationToken.None);
            Assert.Equal(HttpStatusCode.OK, alive.StatusCode);

            var trigger = await db.Database
                .SqlQueryRaw<string>("select tgenabled::text as \"Value\" from pg_trigger where tgname = 'audit_log_no_delete'")
                .SingleAsync();
            Assert.Equal("O", trigger.Trim());
        }
        finally
        {
            if (Directory.Exists(storageRoot))
            {
                Directory.Delete(storageRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task The_command_refuses_a_wrong_confirmation_and_the_on_premise_tenant()
    {
        var storageRoot = Path.Combine(Path.GetTempPath(), $"cantera-lifecycle-{Guid.NewGuid():N}");
        var slug = $"life{Guid.NewGuid().ToString("N")[..8]}";
        var configuration = Configuration(storageRoot);

        try
        {
            await ProvisionAsync(configuration, slug, $"{slug}.test.local");

            await using var provider = BuildProvider(configuration);
            await using var scope = provider.CreateAsyncScope();
            var lifecycle = scope.ServiceProvider.GetRequiredService<ITenantLifecycle>();

            var wrong = await Assert.ThrowsAsync<DomainException>(() =>
                lifecycle.DeleteAsync(slug, "otra-cosa", CancellationToken.None));
            Assert.Equal(ErrorCodes.ValidationFailed, wrong.Code);

            var onPremise = await Assert.ThrowsAsync<DomainException>(() =>
                lifecycle.DeleteAsync(PostgresFixture.LoginSlug, PostgresFixture.LoginSlug, CancellationToken.None));
            Assert.Equal(ErrorCodes.Conflict, onPremise.Code);
        }
        finally
        {
            if (Directory.Exists(storageRoot))
            {
                Directory.Delete(storageRoot, recursive: true);
            }
        }
    }

    private IConfiguration Configuration(string storageRoot) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _fixture.ApplicationConnectionString,
                ["Auth:SigningKey"] = PostgresFixture.SigningKey,
                ["Storage:Root"] = storageRoot,
                ["Hosts:BaseDomain"] = "test.local",
                ["Tenant:Slug"] = PostgresFixture.LoginSlug,
            })
            .Build();

    private static ServiceProvider BuildProvider(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.AddInfrastructure(configuration);
        return services.BuildServiceProvider();
    }

    private static async Task<TenantProvisionResult> ProvisionAsync(
        IConfiguration configuration, string slug, string host)
    {
        await using var provider = BuildProvider(configuration);
        await using var scope = provider.CreateAsyncScope();

        return await scope.ServiceProvider
            .GetRequiredService<ITenantProvisioner>()
            .ProvisionAsync(
                new TenantProvisionRequest(slug, $"{slug}@test.local", Password, "Administrador", "Lifecycle, S.A.", host),
                CancellationToken.None);
    }
}
