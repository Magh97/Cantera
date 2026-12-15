using System.Net;
using System.Net.Http.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// NFR-4.1 and the anonymous auth surface. The binary answers with the headers a reverse proxy
/// used to add, and a script that hammers refresh or login from one address hits a 429 instead
/// of an unlimited password oracle. The account lockout still protects one account; this
/// protects the endpoint.
/// </summary>
public sealed class SecurityHeadersTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public SecurityHeadersTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Every_response_carries_the_security_headers()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/health/version");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());

        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("default-src 'self'", policy, StringComparison.Ordinal);
        Assert.Contains("style-src 'self';", policy, StringComparison.Ordinal);
        Assert.DoesNotContain("'unsafe-inline'", policy, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(
            response.Headers.GetValues("X-Correlation-ID").Single()));
    }

    [Fact]
    public async Task The_anonymous_auth_endpoints_are_rate_limited_per_address()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var limited = false;

        for (var attempt = 0; attempt < 130; attempt++)
        {
            var response = await client.PostAsJsonAsync(
                "/api/v1/auth/refresh",
                new { refreshToken = "not-a-token" },
                CancellationToken.None);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                limited = true;
                Assert.Equal("60", response.Headers.GetValues("Retry-After").Single());
                break;
            }

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        Assert.True(limited, "the anonymous refresh endpoint answered every attempt");
    }
}
