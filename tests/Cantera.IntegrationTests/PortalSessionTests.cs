using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-013. The portal session is a twelve-hour bearer with its own audience: it opens the portal and
/// nothing internal, an internal token does not open the portal, and an expired or altered token is
/// refused.
/// </summary>
public sealed class PortalSessionTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public PortalSessionTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_portal_token_opens_the_portal_and_never_an_internal_route()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = Guid.NewGuid();
        var tokens = factory.Services.GetRequiredService<ISessionTokens>();

        var portal = tokens.IssuePortal(candidateId, _fixture.Login.Id);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", portal.AccessToken);

        var session = await client.GetFromJsonAsync<PortalBody>("/api/v1/portal/session", CancellationToken.None);
        Assert.Equal(candidateId, session!.CandidateId);

        var internalCall = await client.GetAsync("/api/v1/requests", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, internalCall.StatusCode);
    }

    [Fact]
    public async Task An_internal_token_does_not_open_the_portal_and_an_expired_one_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var tokens = factory.Services.GetRequiredService<ISessionTokens>();

        using var internalClient = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var internalCall = await internalClient.GetAsync("/api/v1/portal/session", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, internalCall.StatusCode);

        var start = _fixture.Clock.UtcNow;
        using var portalClient = factory.CreateClient();

        // Issue thirteen hours in the past: the token's exp is before now, and the validator reads
        // the wall clock, not the test clock.
        _fixture.Clock.UtcNow = start.AddHours(-13);
        var portal = tokens.IssuePortal(Guid.NewGuid(), _fixture.Login.Id);
        _fixture.Clock.UtcNow = start;
        portalClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", portal.AccessToken);

        try
        {
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                (await portalClient.GetAsync("/api/v1/portal/session", CancellationToken.None)).StatusCode);
        }
        finally
        {
            _fixture.Clock.UtcNow = start;
        }

        portalClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", portal.AccessToken + "x");
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await portalClient.GetAsync("/api/v1/portal/session", CancellationToken.None)).StatusCode);

        portalClient.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await portalClient.GetAsync("/api/v1/portal/session", CancellationToken.None)).StatusCode);
    }

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password = PostgresFixture.LoginPassword },
            CancellationToken.None);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record PortalBody(Guid CandidateId);

    private sealed record TokenBody(string AccessToken);
}
