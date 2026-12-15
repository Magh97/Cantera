using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Iam;

namespace Cantera.IntegrationTests;

/// <summary>
/// S-11. The expensive authenticated families have a per-user window. One account hitting search
/// gets 429 without touching its other routes, and another account keeps its own budget.
/// </summary>
public sealed class AuthenticatedRateLimitTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public AuthenticatedRateLimitTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Search_is_rate_limited_per_user_and_another_user_keeps_its_budget()
    {
        var previous = Environment.GetEnvironmentVariable("RateLimit__Search__PermitLimit");
        Environment.SetEnvironmentVariable("RateLimit__Search__PermitLimit", "2");

        try
        {
            using var factory = new CanteraApiFactory(_fixture);
            using var first = await SignedInAsync(factory, PostgresFixture.LoginEmail, PostgresFixture.LoginPassword);

            Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/api/v1/search?q=ana", CancellationToken.None)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/api/v1/search?q=ana", CancellationToken.None)).StatusCode);

            var limited = await first.GetAsync("/api/v1/search?q=ana", CancellationToken.None);
            Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
            Assert.Equal("60", limited.Headers.GetValues("Retry-After").Single());
            var body = await limited.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
            Assert.Equal("RATE_LIMITED", body!.Code);

            // The window belongs to this policy, not to the account's other routes.
            Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/api/v1/auth/me", CancellationToken.None)).StatusCode);

            var otherEmail = $"rate-{Guid.NewGuid():N}"[..14] + "@login.test";
            await _fixture.CreateUserAsync(otherEmail, Password, RoleKeys.Recruiter);
            using var second = await SignedInAsync(factory, otherEmail, Password);

            Assert.Equal(HttpStatusCode.OK, (await second.GetAsync("/api/v1/search?q=ana", CancellationToken.None)).StatusCode);
        }
        finally
        {
            Environment.SetEnvironmentVariable("RateLimit__Search__PermitLimit", previous);
        }
    }

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email, string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password }, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
