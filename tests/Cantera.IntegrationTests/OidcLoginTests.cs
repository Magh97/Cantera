using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Iam.Oidc;
using Cantera.Application.Tenancy;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-134 and IAM-08. The directory flow with a stub provider: configure it, discover the status,
/// start with state/nonce/PKCE, complete the callback into a one-time ticket, exchange it into a
/// session, and refuse a replayed ticket, a replayed state and an unknown email. The secret never
/// comes back in the settings view.
/// </summary>
public sealed class OidcLoginTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public OidcLoginTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_directory_flow_links_the_account_and_issues_a_session_once()
    {
        var provider = new StubOidcProvider();
        using var factory = new CanteraApiFactory(_fixture, configure: services =>
        {
            services.RemoveAll<IOidcProvider>();
            services.AddSingleton<IOidcProvider>(provider);
        });
        using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        var token = await SignInAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Start from a clean directory, then configure it.
        await PatchAsync(client, new { oidcIssuer = (string?)null });
        var disabled = await client.GetFromJsonAsync<StatusBody>("/api/v1/auth/oidc/status");
        Assert.False(disabled!.Enabled);

        await PatchAsync(client, new
        {
            oidcIssuer = "https://idp.test",
            oidcClientId = "cantera-login",
            oidcSecret = "directory-secret",
        });

        var settings = await client.GetFromJsonAsync<SettingsBody>("/api/v1/settings");
        Assert.Equal("https://idp.test", settings!.OidcIssuer);
        Assert.Equal("cantera-login", settings.OidcClientId);
        Assert.True(settings.OidcHasSecret);
        Assert.DoesNotContain("directory-secret", await client.GetStringAsync("/api/v1/settings"), StringComparison.Ordinal);

        client.DefaultRequestHeaders.Authorization = null;
        var status = await client.GetFromJsonAsync<StatusBody>("/api/v1/auth/oidc/status");
        Assert.True(status!.Enabled);

        var start = await client.GetAsync("/api/v1/auth/oidc/start");
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);

        var location = start.Headers.Location!.ToString();
        Assert.StartsWith("https://idp.test/authorize?", location, StringComparison.Ordinal);

        var query = QueryHelpers.ParseQuery(location[(location.IndexOf('?', StringComparison.Ordinal) + 1)..]);
        var state = query["state"].ToString();
        Assert.False(string.IsNullOrWhiteSpace(state));
        Assert.Equal("cantera-login", query["client_id"].ToString());
        Assert.Equal("S256", query["code_challenge_method"].ToString());
        Assert.False(string.IsNullOrWhiteSpace(query["code_challenge"].ToString()));

        var callback = await client.GetAsync(
            $"/api/v1/auth/oidc/callback?code=the-code&state={Uri.EscapeDataString(state)}");
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);

        var callbackLocation = callback.Headers.Location!.ToString();
        Assert.StartsWith("/#oidc_ticket=", callbackLocation, StringComparison.Ordinal);
        Assert.DoesNotContain("?", callbackLocation, StringComparison.Ordinal);
        var ticket = Uri.UnescapeDataString(callbackLocation["/#oidc_ticket=".Length..]);

        var exchange = await client.PostAsJsonAsync("/api/v1/auth/oidc/exchange", new { ticket });
        Assert.Equal(HttpStatusCode.OK, exchange.StatusCode);

        var pair = await exchange.Content.ReadFromJsonAsync<TokenBody>();
        Assert.NotNull(pair);
        Assert.False(string.IsNullOrWhiteSpace(pair.AccessToken));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", pair.AccessToken);
        var me = await client.GetFromJsonAsync<MeBody>("/api/v1/auth/me");
        Assert.Equal(PostgresFixture.LoginEmail, me!.Email);

        // The ticket is spent, and so is the state.
        var replay = await client.PostAsJsonAsync("/api/v1/auth/oidc/exchange", new { ticket });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        var replayBody = await replay.Content.ReadFromJsonAsync<ErrorBody>();
        Assert.Equal("OIDC_TICKET_INVALID", replayBody!.Code);

        var stateReplay = await client.GetAsync(
            $"/api/v1/auth/oidc/callback?code=the-code&state={Uri.EscapeDataString(state)}");
        Assert.Equal(HttpStatusCode.Redirect, stateReplay.StatusCode);
        Assert.Contains("#oidc_error=OIDC_STATE_INVALID", stateReplay.Headers.Location!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_directory_email_is_not_provisioned()
    {
        var provider = new StubOidcProvider
        {
            Identity = new OidcIdentity("sub-unknown", "nobody@login.test", EmailVerified: true),
        };

        using var factory = new CanteraApiFactory(_fixture, configure: services =>
        {
            services.RemoveAll<IOidcProvider>();
            services.AddSingleton<IOidcProvider>(provider);
        });
        using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        var token = await SignInAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        await PatchAsync(client, new { oidcIssuer = "https://idp.test", oidcClientId = "cantera-login" });
        client.DefaultRequestHeaders.Authorization = null;

        var start = await client.GetAsync("/api/v1/auth/oidc/start");
        var location = start.Headers.Location!.ToString();
        var state = QueryHelpers.ParseQuery(location[(location.IndexOf('?', StringComparison.Ordinal) + 1)..])["state"].ToString();

        var callback = await client.GetAsync(
            $"/api/v1/auth/oidc/callback?code=the-code&state={Uri.EscapeDataString(state)}");

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Contains("#oidc_error=OIDC_ACCOUNT_NOT_FOUND", callback.Headers.Location!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_account_with_a_local_factor_gets_the_code_step_after_the_directory()
    {
        var email = $"oidc-mfa-{Guid.NewGuid():N}@login.test";
        await _fixture.CreateUserAsync(email, Password, "administrator");

        var provider = new StubOidcProvider
        {
            Identity = new OidcIdentity("sub-mfa", email, EmailVerified: true),
        };

        using var factory = new CanteraApiFactory(_fixture, configure: services =>
        {
            services.RemoveAll<IOidcProvider>();
            services.AddSingleton<IOidcProvider>(provider);
        });
        using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        var token = await SignInAsync(client, email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var enrolled = await client.PostAsync("/api/v1/auth/mfa/enroll", content: null, CancellationToken.None);
        var enrollment = await enrolled.Content.ReadFromJsonAsync<EnrollmentBody>();
        var code = TestTotp.Code(enrollment!.Secret, _fixture.Clock.UtcNow);

        var confirmed = await client.PostAsJsonAsync(
            "/api/v1/auth/mfa/confirm", new { secret = enrollment.Secret, code });
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);

        await PatchAsync(client, new { oidcIssuer = "https://idp.test", oidcClientId = "cantera-login" });
        client.DefaultRequestHeaders.Authorization = null;

        try
        {
            var start = await client.GetAsync("/api/v1/auth/oidc/start");
            var location = start.Headers.Location!.ToString();
            var state = QueryHelpers.ParseQuery(location[(location.IndexOf('?', StringComparison.Ordinal) + 1)..])["state"].ToString();

            var callback = await client.GetAsync(
                $"/api/v1/auth/oidc/callback?code=the-code&state={Uri.EscapeDataString(state)}");
            var ticket = Uri.UnescapeDataString(
                callback.Headers.Location!.ToString()["/#oidc_ticket=".Length..]);

            var exchange = await client.PostAsJsonAsync("/api/v1/auth/oidc/exchange", new { ticket });
            Assert.Equal(HttpStatusCode.OK, exchange.StatusCode);

            var challenged = await exchange.Content.ReadFromJsonAsync<ExchangeBody>();
            Assert.True(challenged!.MfaRequired);
            Assert.Null(challenged.AccessToken);
            Assert.False(string.IsNullOrWhiteSpace(challenged.MfaChallenge));

            // S-07. Confirmation consumed the current TOTP step; use the next window to sign in.
            var verify = await client.PostAsJsonAsync(
                "/api/v1/auth/mfa/verify",
                new
                {
                    challenge = challenged.MfaChallenge,
                    code = TestTotp.Code(enrollment.Secret, _fixture.Clock.UtcNow.AddSeconds(30)),
                });

            Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
            var pair = await verify.Content.ReadFromJsonAsync<TokenBody>();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", pair!.AccessToken);

            var me = await client.GetFromJsonAsync<MeBody>("/api/v1/auth/me");
            Assert.Equal(email, me!.Email);
        }
        finally
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            await PatchAsync(client, new { oidcIssuer = (string?)null });
        }
    }

    private static async Task<string> SignInAsync(HttpClient client, string? email = null)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = email ?? PostgresFixture.LoginEmail, password = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TokenBody>();
        return body!.AccessToken;
    }

    private static async Task PatchAsync(HttpClient client, object body)
    {
        var response = await client.PatchAsJsonAsync("/api/v1/settings", body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private sealed class StubOidcProvider : IOidcProvider
    {
        public OidcIdentity Identity { get; set; } = new("sub-admin", PostgresFixture.LoginEmail, true);

        public Task<string> BuildAuthorizeUrlAsync(
            OidcConfiguration configuration,
            string redirectUri,
            string state,
            string nonce,
            string codeChallenge,
            CancellationToken cancellationToken) =>
            Task.FromResult(
                $"{configuration.Issuer.TrimEnd('/')}/authorize?client_id={Uri.EscapeDataString(configuration.ClientId)}"
                + $"&state={Uri.EscapeDataString(state)}&nonce={Uri.EscapeDataString(nonce)}"
                + $"&redirect_uri={Uri.EscapeDataString(redirectUri)}"
                + $"&code_challenge={Uri.EscapeDataString(codeChallenge)}&code_challenge_method=S256");

        public Task<OidcIdentity> ExchangeAsync(
            OidcConfiguration configuration,
            string redirectUri,
            string code,
            string codeVerifier,
            string nonce,
            CancellationToken cancellationToken) =>
            Task.FromResult(Identity);
    }

    private sealed record StatusBody(bool Enabled);

    private sealed record SettingsBody(string? OidcIssuer, string? OidcClientId, bool OidcHasSecret);

    private sealed record TokenBody(string AccessToken);

    private sealed record ExchangeBody(
        string? AccessToken,
        bool MfaRequired,
        string? MfaChallenge,
        int? MfaExpiresIn);

    private sealed record EnrollmentBody(string Secret);

    private sealed record MeBody(string Email);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
