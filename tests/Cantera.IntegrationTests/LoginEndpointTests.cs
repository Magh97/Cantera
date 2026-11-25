using Cantera.Application.Abstractions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// The HTTP layer the contract declares: 200 with the pair, 401 with code and
/// correlation id. The handler tests prove the rule; this one proves the envelope,
/// which is the part a client actually reads.
/// </summary>
public sealed class LoginEndpointTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public LoginEndpointTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_wrong_password_answers_401_with_the_code_and_a_correlation_id()
    {
        await _fixture.CreateUserAsync("api-wrong@login.test", Password);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "api-wrong@login.test", password = "not-the-password" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.NotNull(body);
        Assert.Equal("INVALID_CREDENTIALS", body.Code);
        Assert.False(string.IsNullOrWhiteSpace(body.CorrelationId));
        Assert.Null(body.Field);
    }

    [Fact]
    public async Task A_valid_credential_answers_200_with_the_pair()
    {
        await _fixture.CreateUserAsync("api-valid@login.test", Password);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "api-valid@login.test", password = Password },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        Assert.NotNull(body);
        Assert.False(string.IsNullOrWhiteSpace(body.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(body.RefreshToken));
        Assert.Equal(480 * 60, body.ExpiresIn);
    }

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);

    private sealed record TokenBody(string AccessToken, string RefreshToken, int ExpiresIn);

    /// <summary>Hosts the real API against the container, with the movable test clock.</summary>
    private sealed class CanteraApiFactory : WebApplicationFactory<Program>
    {
        public CanteraApiFactory(PostgresFixture fixture)
        {
            // The host reads its configuration when CreateBuilder runs, which is before
            // ConfigureAppConfiguration is applied; the environment is the only channel
            // early enough. Collections are not parallelized in this assembly, so the
            // process-wide values cannot race between classes.
            Environment.SetEnvironmentVariable("ConnectionStrings__Default", fixture.ApplicationConnectionString);
            Environment.SetEnvironmentVariable("Tenant__Slug", PostgresFixture.LoginSlug);
            Environment.SetEnvironmentVariable("Auth__SigningKey", PostgresFixture.SigningKey);
            Environment.SetEnvironmentVariable("Database__MigrateOnStart", "false");

            _fixture = fixture;
        }

        private readonly PostgresFixture _fixture;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureTestServices(services => services.AddSingleton<IClock>(_fixture.Clock));
        }
    }
}
