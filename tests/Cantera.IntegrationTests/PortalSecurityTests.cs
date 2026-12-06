using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-026. The portal keeps the same perimeter as the internal surface: security headers, a per
/// address rate limit, a token that only opens its own tenant and logs that never carry the CURP.
/// </summary>
public sealed class PortalSecurityTests : IClassFixture<PostgresFixture>
{
    private const string Curp = "GALM900515HDFRZSA1";

    private readonly PostgresFixture _fixture;

    public PortalSecurityTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_portal_answers_with_the_security_headers_and_rate_limits_by_address()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var first = await client.PostAsJsonAsync(
            "/api/v1/portal/auth",
            new { accessId = Guid.Empty, curp = Curp },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Equal("nosniff", first.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", first.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains(
            "default-src 'self'",
            first.Headers.GetValues("Content-Security-Policy").Single(),
            StringComparison.Ordinal);

        var limited = false;

        for (var attempt = 0; attempt < 25; attempt++)
        {
            var response = await client.PostAsJsonAsync(
                "/api/v1/portal/auth",
                new { accessId = Guid.Empty, curp = Curp },
                CancellationToken.None);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                limited = true;
                break;
            }
        }

        Assert.True(limited, "The portal sign-in did not hit the per-address rate limit.");
    }

    [Fact]
    public async Task A_portal_token_from_another_tenant_is_refused_by_the_host()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var tokens = factory.Services.GetRequiredService<ISessionTokens>();
        var session = tokens.IssuePortal(Guid.NewGuid(), _fixture.Acme.Id);

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        var response = await client.GetAsync("/api/v1/portal/session", CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_curp_never_reaches_the_logs()
    {
        var logs = new RecordingLoggerProvider();
        using var factory = new CanteraApiFactory(_fixture, configure: services =>
            services.AddSingleton<ILoggerProvider>(logs));
        using var client = factory.CreateClient();

        await client.PostAsJsonAsync(
            "/api/v1/portal/auth",
            new { accessId = Guid.NewGuid(), curp = Curp },
            CancellationToken.None);

        Assert.DoesNotContain(logs.Lines, line => line.Contains(Curp, StringComparison.Ordinal));
        Assert.NotEmpty(logs.Lines);
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => new RecordingLogger(Lines);

        public void Dispose()
        {
        }
    }

    private sealed class RecordingLogger(ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            lines.Enqueue(formatter(state, exception));
    }
}
