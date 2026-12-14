using Cantera.Domain.Iam;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Cantera.IntegrationTests;

/// <summary>
/// IAM-04 and IAM-05 through HTTP: no token is refused, a token without the role is
/// forbidden, the role is read on every request so removing it takes effect immediately,
/// and a deactivated account stops working before its token expires.
/// </summary>
public sealed class AuthorizationTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public AuthorizationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_request_without_a_token_is_401_on_the_profile()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/auth/me", CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("UNAUTHORIZED", body!.Code);
    }

    [Fact]
    public async Task The_profile_returns_the_roles_the_account_holds_right_now()
    {
        await _fixture.CreateUserAsync("approver@login.test", Password, RoleKeys.Approver);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        var token = await SignInAsync(client, "approver@login.test");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/v1/auth/me", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ProfileBody>(CancellationToken.None);
        Assert.Equal("approver@login.test", body!.Email);
        Assert.Contains(RoleKeys.Approver, body.Roles);
    }

    [Fact]
    public async Task A_token_without_the_role_is_403_not_401()
    {
        await _fixture.CreateUserAsync("nobody@login.test", Password);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        var token = await SignInAsync(client, "nobody@login.test");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/v1/roles", CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("FORBIDDEN", body!.Code);
    }

    [Fact]
    public async Task The_administrator_reads_the_seeded_roles()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        var token = await SignInAsync(client, PostgresFixture.LoginEmail);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/v1/roles", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var roles = await response.Content.ReadFromJsonAsync<List<RoleBody>>(CancellationToken.None);
        Assert.Equal(7, roles!.Count);
    }

    [Fact]
    public async Task Removing_the_role_takes_effect_on_the_next_request()
    {
        var user = await _fixture.CreateUserAsync("demoted@login.test", Password, RoleKeys.Administrator);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        var token = await SignInAsync(client, "demoted@login.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/roles", CancellationToken.None)).StatusCode);

        await _fixture.RemoveRolesAsync(user.Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/roles", CancellationToken.None)).StatusCode);
    }

    [Fact]
    public async Task A_deactivated_account_stops_working_before_its_token_expires()
    {
        await _fixture.CreateUserAsync("leaving@login.test", Password, RoleKeys.Administrator);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        var token = await SignInAsync(client, "leaving@login.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/roles", CancellationToken.None)).StatusCode);

        await _fixture.DeactivateAsync("leaving@login.test");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me", CancellationToken.None)).StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_family_so_its_refresh_token_stops_working()
    {
        await _fixture.CreateUserAsync("signing-out@login.test", Password);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "signing-out@login.test", password = Password },
            CancellationToken.None);
        var cookie = RefreshCookie(login);
        var session = await login.Content.ReadFromJsonAsync<SessionBody>(CancellationToken.None);
        Assert.NotNull(session);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        var logout = await client.PostAsync("/api/v1/auth/logout", content: null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        // The cookie the browser held is revoked with the family, even if the browser still sends it.
        client.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", cookie);

        var refresh = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        var body = await refresh.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("TOKEN_REUSED", body!.Code);
    }

    private static async Task<string> SignInAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password = Password },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SessionBody>(CancellationToken.None);
        return body!.AccessToken;
    }

    private static string RefreshCookie(HttpResponseMessage response)
    {
        var header = response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(value => value.StartsWith("cantera_refresh=", StringComparison.Ordinal))
            : null;

        Assert.False(string.IsNullOrWhiteSpace(header), "the response did not set the refresh cookie");
        return header!.Split(';', 2)[0];
    }

    private sealed record SessionBody(string AccessToken, int ExpiresIn);

    private sealed record ProfileBody(Guid Id, string Email, string FullName, List<string> Roles);

    private sealed record RoleBody(Guid Id, string Key, string Name, bool Fixed);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
