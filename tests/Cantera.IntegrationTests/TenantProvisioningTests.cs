using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Cantera.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-131 and TEN-07. One provisioning call creates the tenant, its catalogues, its first
/// administrator, its host and its storage prefix; the administrator signs in on that host, and a
/// second call with the same slug is a conflict that leaves the first tenant untouched.
/// </summary>
public sealed class TenantProvisioningTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public TenantProvisioningTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Provisioning_creates_the_tenant_its_catalogues_admin_host_and_prefix()
    {
        var slug = "prov" + Guid.NewGuid().ToString("N")[..8];
        var host = $"{slug}.test.local";
        var storageRoot = Path.Combine(Path.GetTempPath(), $"cantera-provision-{Guid.NewGuid():N}");

        try
        {
            var result = await ProvisionAsync(slug, host, storageRoot);

            Assert.Equal(slug, result.Slug);
            Assert.Equal(host, result.Host);
            Assert.True(Directory.Exists(Path.Combine(
                storageRoot, result.StoragePrefix.Replace('/', Path.DirectorySeparatorChar))));

            await using var db = _fixture.CreateContext();
            await using var transaction = await db.BeginTenantTransactionAsync(result.TenantId);

            var admin = await db.UserAccounts.AsNoTracking()
                .SingleAsync(account => account.Email == $"{slug}@test.local");

            Assert.Equal(6, await db.Roles.CountAsync());
            Assert.Equal(4, await db.PublicationChannels.CountAsync());
            Assert.Equal(6, await db.DocumentTypes.CountAsync());
            Assert.Equal(8, await db.PipelineStages.CountAsync());
            Assert.Equal(6, await db.RejectionReasons.CountAsync());
            Assert.Equal(5, await db.Competencies.CountAsync());
            Assert.True(await db.NotificationTemplates.AnyAsync());
            Assert.True(await db.UserRoles.AnyAsync(assignment => assignment.UserId == admin.Id));
            Assert.Equal(
                host,
                await db.TenantHosts
                    .Where(entry => entry.TenantId == result.TenantId)
                    .Select(entry => entry.Host)
                    .SingleAsync());

            await transaction.CommitAsync();

            using var factory = new CanteraApiFactory(_fixture, baseDomain: "test.local");
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Host = host;

            var login = await client.PostAsJsonAsync(
                "/api/v1/auth/login",
                new { email = $"{slug}@test.local", password = Password },
                CancellationToken.None);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);

            var tokens = await login.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

            var me = await client.GetFromJsonAsync<MeBody>("/api/v1/auth/me", CancellationToken.None);
            Assert.Equal($"{slug}@test.local", me!.Email);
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
    public async Task Provisioning_the_same_slug_twice_is_a_conflict()
    {
        var slug = "prov" + Guid.NewGuid().ToString("N")[..8];
        var storageRoot = Path.Combine(Path.GetTempPath(), $"cantera-provision-{Guid.NewGuid():N}");

        try
        {
            var first = await ProvisionAsync(slug, null, storageRoot);
            var failure = await Assert.ThrowsAsync<DomainException>(() => ProvisionAsync(slug, null, storageRoot));

            Assert.Equal(ErrorCodes.Conflict, failure.Code);

            await using var db = _fixture.CreateContext();
            await using var transaction = await db.BeginTenantTransactionAsync(first.TenantId);
            Assert.Equal(1, await db.UserAccounts.CountAsync(account => account.Email == $"{slug}@test.local"));
            await transaction.CommitAsync();
        }
        finally
        {
            if (Directory.Exists(storageRoot))
            {
                Directory.Delete(storageRoot, recursive: true);
            }
        }
    }

    private async Task<TenantProvisionResult> ProvisionAsync(string slug, string? host, string storageRoot)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _fixture.ApplicationConnectionString,
                ["Auth:SigningKey"] = PostgresFixture.SigningKey,
                ["Storage:Root"] = storageRoot,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddInfrastructure(configuration);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        return await scope.ServiceProvider
            .GetRequiredService<ITenantProvisioner>()
            .ProvisionAsync(
                new TenantProvisionRequest(
                    slug, $"{slug}@test.local", Password, "Administrador", "Provisioning, S.A.", host),
                CancellationToken.None);
    }

    private sealed record TokenBody(string AccessToken);

    private sealed record MeBody(Guid Id, string Email);
}
