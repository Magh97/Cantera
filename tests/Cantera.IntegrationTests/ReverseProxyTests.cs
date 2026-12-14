using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// Behind a reverse proxy the public host and scheme arrive in X-Forwarded-*. The refresh cookie
/// is scoped to the public origin, so the same-origin check, the Secure flag and tenant resolution
/// must read the effective values. The forwarded headers are trusted only from a known proxy, so a
/// direct client cannot spoof the tenant host.
/// </summary>
public sealed class ReverseProxyTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public ReverseProxyTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Refresh_accepts_the_public_origin_when_the_trusted_proxy_forwards_the_host()
    {
        var email = "proxy-refresh@login.test";
        await _fixture.CreateUserAsync(email, Password);

        using var factory = new CanteraApiFactory(
            _fixture,
            configure: services => services.AddSingleton<IStartupFilter>(
                new RemoteIpStartupFilter(IPAddress.Loopback)));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var cookie = await LoginCookieAsync(client, email);

        var request = Request("/api/v1/auth/refresh", CookiePair(cookie));
        request.Headers.TryAddWithoutValidation("Origin", "https://cantera.example");
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", "203.0.113.10");
        request.Headers.TryAddWithoutValidation("X-Forwarded-Host", "cantera.example");
        request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");

        var refreshed = await client.SendAsync(request, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);

        // The proxy terminates TLS: the rotated cookie must still be Secure.
        var rotated = RefreshCookie(refreshed);
        Assert.Contains("secure", rotated, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Refresh_refuses_a_foreign_origin_even_with_a_valid_cookie()
    {
        var email = "proxy-foreign@login.test";
        await _fixture.CreateUserAsync(email, Password);

        using var factory = new CanteraApiFactory(
            _fixture,
            configure: services => services.AddSingleton<IStartupFilter>(
                new RemoteIpStartupFilter(IPAddress.Loopback)));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var cookie = await LoginCookieAsync(client, email);

        var request = Request("/api/v1/auth/refresh", CookiePair(cookie));
        request.Headers.TryAddWithoutValidation("Origin", "https://evil.example");

        var refreshed = await client.SendAsync(request, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, refreshed.StatusCode);
    }

    [Fact]
    public async Task Forwarded_headers_from_an_untrusted_peer_do_not_change_the_origin()
    {
        var email = "proxy-untrusted@login.test";
        await _fixture.CreateUserAsync(email, Password);

        // The peer is not loopback and is not in ForwardedHeaders:KnownProxies, so the header is
        // ignored and the request stays on the internal host.
        using var factory = new CanteraApiFactory(
            _fixture,
            configure: services => services.AddSingleton<IStartupFilter>(
                new RemoteIpStartupFilter(IPAddress.Parse("203.0.113.50"))));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var cookie = await LoginCookieAsync(client, email);

        var request = Request("/api/v1/auth/refresh", CookiePair(cookie));
        request.Headers.TryAddWithoutValidation("Origin", "https://cantera.example");
        request.Headers.TryAddWithoutValidation("X-Forwarded-Host", "cantera.example");
        request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");

        var refreshed = await client.SendAsync(request, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, refreshed.StatusCode);
    }

    private static HttpRequestMessage Request(string path, string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new { }),
        };

        request.Headers.TryAddWithoutValidation("Cookie", cookie);
        return request;
    }

    private static async Task<string> LoginCookieAsync(HttpClient client, string email)
    {
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password = Password },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return RefreshCookie(login);
    }

    private static string RefreshCookie(HttpResponseMessage response)
    {
        var header = response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(value => value.StartsWith("cantera_refresh=", StringComparison.Ordinal))
            : null;

        Assert.False(string.IsNullOrWhiteSpace(header), "the response did not set the refresh cookie");
        return header!;
    }

    private static string CookiePair(string setCookie) => setCookie.Split(';', 2)[0];

    /// <summary>TestServer does not set a peer address; the forwarded-header check needs one.</summary>
    private sealed class RemoteIpStartupFilter(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, following) =>
            {
                context.Connection.RemoteIpAddress = address;
                await following();
            });

            next(app);
        };
    }
}
