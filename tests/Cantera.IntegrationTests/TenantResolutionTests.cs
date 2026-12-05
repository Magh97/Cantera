using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Tenancy;
using Cantera.Infrastructure.Tenancy;
using Microsoft.Extensions.Configuration;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-130 and TEN-07. The host is the tenant: an explicit row wins, a subdomain of the base domain
/// resolves by slug, an unknown host is a 404, and a session from one tenant is refused on another
/// tenant's host. With no base domain the on-premise <c>Tenant:Slug</c> still answers.
/// </summary>
public sealed class TenantResolutionTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public TenantResolutionTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task An_exact_host_row_resolves_its_tenant()
    {
        var host = $"reclutamiento-{Guid.NewGuid():N}.example.mx";
        await AddHostAsync(_fixture.Globex.Id, host);

        await using var db = _fixture.CreateContext();
        var tenant = await Resolver(db, "test.local").ResolveAsync(host, CancellationToken.None);

        Assert.NotNull(tenant);
        Assert.Equal(_fixture.Globex.Id, tenant.Id);
        Assert.Equal("globex", tenant.Slug);
    }

    [Fact]
    public async Task A_subdomain_of_the_base_domain_resolves_by_slug()
    {
        await using var db = _fixture.CreateContext();

        var tenant = await Resolver(db, "test.local")
            .ResolveAsync("globex.test.local", CancellationToken.None);

        Assert.NotNull(tenant);
        Assert.Equal(_fixture.Globex.Id, tenant.Id);
    }

    [Fact]
    public async Task An_unknown_host_under_the_base_domain_is_null()
    {
        await using var db = _fixture.CreateContext();

        var tenant = await Resolver(db, "test.local")
            .ResolveAsync($"nobody-{Guid.NewGuid():N}.test.local", CancellationToken.None);

        Assert.Null(tenant);
    }

    [Fact]
    public async Task Without_a_base_domain_the_configured_slug_still_answers()
    {
        await using var db = _fixture.CreateContext();

        var tenant = await Resolver(db, baseDomain: string.Empty)
            .ResolveAsync("localhost", CancellationToken.None);

        Assert.NotNull(tenant);
        Assert.Equal(_fixture.Login.Id, tenant.Id);
    }

    [Fact]
    public async Task The_version_endpoint_reports_the_host_tenant_and_refuses_an_unknown_one()
    {
        using var factory = new CanteraApiFactory(_fixture, baseDomain: "test.local");
        using var client = factory.CreateClient();

        client.DefaultRequestHeaders.Host = "globex.test.local";
        var version = await client.GetAsync("/api/v1/health/version", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, version.StatusCode);
        var body = await version.Content.ReadFromJsonAsync<VersionBody>(CancellationToken.None);
        Assert.Equal("globex", body!.Tenant);

        client.DefaultRequestHeaders.Host = $"nobody-{Guid.NewGuid():N}.test.local";
        var unknown = await client.GetAsync("/api/v1/health/version", CancellationToken.None);

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        var error = await unknown.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("TENANT_NOT_FOUND", error!.Code);
    }

    [Fact]
    public async Task Sign_in_on_an_unknown_host_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture, baseDomain: "test.local");
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Host = $"nobody-{Guid.NewGuid():N}.test.local";

        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = PostgresFixture.LoginEmail, password = PostgresFixture.LoginPassword },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("TENANT_NOT_FOUND", error!.Code);
    }

    [Fact]
    public async Task A_session_from_one_tenant_is_refused_on_another_tenants_host()
    {
        using var factory = new CanteraApiFactory(_fixture, baseDomain: "test.local");
        using var client = factory.CreateClient();

        client.DefaultRequestHeaders.Host = "login.test.local";
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = PostgresFixture.LoginEmail, password = PostgresFixture.LoginPassword },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var tokens = await login.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var own = await client.GetAsync("/api/v1/auth/me", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);

        client.DefaultRequestHeaders.Host = "globex.test.local";
        var foreign = await client.GetAsync("/api/v1/auth/me", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, foreign.StatusCode);
    }

    private static EfTenantResolver Resolver(Cantera.Infrastructure.Persistence.CanteraDbContext db, string baseDomain) =>
        new(
            db,
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Hosts:BaseDomain"] = baseDomain,
                    ["Tenant:Slug"] = PostgresFixture.LoginSlug,
                })
                .Build());

    private async Task AddHostAsync(Guid tenantId, string host)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId);

        db.TenantHosts.Add(new TenantHost
        {
            TenantId = tenantId,
            Host = host,
            CreatedAt = DateTimeOffset.UtcNow,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private sealed record VersionBody(string Tenant, string Version, string Migration);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
