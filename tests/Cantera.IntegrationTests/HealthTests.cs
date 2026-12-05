using System.Net;
using System.Net.Http.Json;
using Cantera.Infrastructure.System;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-008, the criterion in full: with the database unreachable, readiness answers 503
/// inside five seconds while liveness stays 200. The broken case runs against a host
/// pointed at a closed port, which is a stopped database from the socket's point of view.
/// </summary>
public sealed class HealthTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public HealthTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Liveness_answers_200_with_the_database_reachable()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/health/live", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Readiness_answers_200_and_version_names_tenant_binary_and_schema()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var ready = await client.GetAsync("/api/v1/health/ready", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);

        var version = await client.GetAsync("/api/v1/health/version", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, version.StatusCode);

        var body = await version.Content.ReadFromJsonAsync<VersionBody>(CancellationToken.None);
        Assert.Equal(PostgresFixture.LoginSlug, body!.Tenant);
        // Whatever the build stamped, not a number typed into the test: a literal here turns every
        // version bump into a failing test that says nothing about the endpoint.
        Assert.Equal(typeof(SystemProbe).Assembly.GetName().Version?.ToString(3), body.Version);
        // The applied migration, whatever its name is today: a 14-digit stamp and a name.
        Assert.Matches(@"^\d{14}_[A-Za-z0-9]+$", body.Migration);
    }

    [Fact]
    public async Task With_the_database_unreachable_readiness_answers_503_and_liveness_stays_200()
    {
        // Port 1 has nothing listening: connecting fails fast, which is what a stopped
        // database looks like to a socket.
        const string unreachable = "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1";

        using var factory = new CanteraApiFactory(_fixture, unreachable);
        using var client = factory.CreateClient();

        var started = System.Diagnostics.Stopwatch.StartNew();
        var ready = await client.GetAsync("/api/v1/health/ready", CancellationToken.None);
        started.Stop();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(5), $"Readiness took {started.Elapsed}.");

        var live = await client.GetAsync("/api/v1/health/live", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    }

    private sealed record VersionBody(string Tenant, string Version, string Migration);
}
