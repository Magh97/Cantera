using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Tenancy;
using Cantera.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-133 and TEN-07. Two tenants on one deployment: the same email is two accounts, each host reads
/// only its own rows, and alternating requests on the same client and connection pool never carry the
/// previous tenant's binding.
/// </summary>
public sealed class TenantDeploymentIsolationTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public TenantDeploymentIsolationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Two_hosts_share_the_deployment_and_never_share_a_row()
    {
        var storageRoot = Path.Combine(Path.GetTempPath(), $"cantera-isolation-{Guid.NewGuid():N}");
        var first = $"iso{Guid.NewGuid().ToString("N")[..8]}";
        var second = $"iso{Guid.NewGuid().ToString("N")[..8]}";
        var email = $"shared-{Guid.NewGuid():N}@test.local";
        var alphaCode = $"ALPHA{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
        var betaCode = $"BETA{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
        var configuration = Configuration(storageRoot);

        try
        {
            await ProvisionAsync(configuration, first, $"{first}.test.local", email);
            await ProvisionAsync(configuration, second, $"{second}.test.local", email);

            using var factory = new CanteraApiFactory(_fixture, baseDomain: "test.local");
            using var client = factory.CreateClient();

            var alphaToken = await SignInAsync(client, $"{first}.test.local", email);
            var betaToken = await SignInAsync(client, $"{second}.test.local", email);

            var alphaMe = await ReadAsync<MeBody>(client, "/api/v1/auth/me", $"{first}.test.local", alphaToken);
            var betaMe = await ReadAsync<MeBody>(client, "/api/v1/auth/me", $"{second}.test.local", betaToken);

            Assert.Equal(email, alphaMe.Email);
            Assert.Equal(email, betaMe.Email);
            Assert.NotEqual(alphaMe.Id, betaMe.Id);

            var alphaUnit = await SendAsync(
                client, HttpMethod.Post, "/api/v1/org-units", $"{first}.test.local", alphaToken,
                new { code = alphaCode, name = "Unidad Alfa" });
            Assert.True(alphaUnit.IsSuccessStatusCode);

            var betaUnit = await SendAsync(
                client, HttpMethod.Post, "/api/v1/org-units", $"{second}.test.local", betaToken,
                new { code = betaCode, name = "Unidad Beta" });
            Assert.True(betaUnit.IsSuccessStatusCode);

            // Alternating on the same HttpClient: the pool reuses connections, the request scope
            // binds the tenant, and transaction-local set_config cannot leak to the next request.
            for (var pass = 0; pass < 4; pass++)
            {
                var alphaUnits = await ReadTextAsync(
                    client, "/api/v1/org-units", $"{first}.test.local", alphaToken);
                Assert.Contains(alphaCode, alphaUnits, StringComparison.Ordinal);
                Assert.DoesNotContain(betaCode, alphaUnits, StringComparison.Ordinal);

                var betaUnits = await ReadTextAsync(
                    client, "/api/v1/org-units", $"{second}.test.local", betaToken);
                Assert.Contains(betaCode, betaUnits, StringComparison.Ordinal);
                Assert.DoesNotContain(alphaCode, betaUnits, StringComparison.Ordinal);
            }

            var crossHost = await SendAsync(
                client, HttpMethod.Get, "/api/v1/auth/me", $"{second}.test.local", alphaToken);

            Assert.Equal(HttpStatusCode.Unauthorized, crossHost.StatusCode);
        }
        finally
        {
            if (Directory.Exists(storageRoot))
            {
                Directory.Delete(storageRoot, recursive: true);
            }
        }
    }

    private IConfiguration Configuration(string storageRoot) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _fixture.ApplicationConnectionString,
                ["Auth:SigningKey"] = PostgresFixture.SigningKey,
                ["Storage:Root"] = storageRoot,
                ["Hosts:BaseDomain"] = "test.local",
                ["Tenant:Slug"] = PostgresFixture.LoginSlug,
            })
            .Build();

    private static async Task<TenantProvisionResult> ProvisionAsync(
        IConfiguration configuration, string slug, string host, string email)
    {
        var services = new ServiceCollection();
        services.AddInfrastructure(configuration);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        return await scope.ServiceProvider
            .GetRequiredService<ITenantProvisioner>()
            .ProvisionAsync(
                new TenantProvisionRequest(slug, email, Password, "Administrador", "Isolation, S.A.", host),
                CancellationToken.None);
    }

    private static async Task<string> SignInAsync(HttpClient client, string host, string email)
    {
        var response = await SendAsync(
            client, HttpMethod.Post, "/api/v1/auth/login", host, token: null,
            new { email, password = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var tokens = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        Assert.NotNull(tokens);
        return tokens.AccessToken;
    }

    private static async Task<T> ReadAsync<T>(HttpClient client, string path, string host, string token)
    {
        var response = await SendAsync(client, HttpMethod.Get, path, host, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<T>(CancellationToken.None);
        Assert.NotNull(body);
        return body;
    }

    private static async Task<string> ReadTextAsync(HttpClient client, string path, string host, string token)
    {
        var response = await SendAsync(client, HttpMethod.Get, path, host, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(CancellationToken.None);
    }

    private static Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        string host,
        string? token,
        object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Host = host;

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return client.SendAsync(request, CancellationToken.None);
    }

    private sealed record TokenBody(string AccessToken);

    private sealed record MeBody(Guid Id, string Email);
}
