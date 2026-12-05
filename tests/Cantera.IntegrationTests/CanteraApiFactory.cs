using Cantera.Application.Abstractions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// Hosts the real API against the container, with the movable test clock. Configuration
/// arrives through the environment because the host reads it when CreateBuilder runs,
/// which is before ConfigureAppConfiguration is applied; collections are not parallelized
/// in this assembly, so the process-wide values cannot race between classes.
/// </summary>
public sealed class CanteraApiFactory : WebApplicationFactory<Program>
{
    private readonly PostgresFixture _fixture;
    private readonly Action<IServiceCollection>? _configure;

    public CanteraApiFactory(
        PostgresFixture fixture,
        string? connectionString = null,
        string? licensePath = null,
        bool mfaRequired = false,
        string? baseDomain = null,
        Action<IServiceCollection>? configure = null)
    {
        _fixture = fixture;
        _configure = configure;

        Environment.SetEnvironmentVariable(
            "ConnectionStrings__Default",
            connectionString ?? fixture.ApplicationConnectionString);
        Environment.SetEnvironmentVariable("Tenant__Slug", PostgresFixture.LoginSlug);
        Environment.SetEnvironmentVariable("Auth__SigningKey", PostgresFixture.SigningKey);
        Environment.SetEnvironmentVariable("Database__MigrateOnStart", "false");
        Environment.SetEnvironmentVariable("License__Path", licensePath ?? TestLicense.ValidPath);
        Environment.SetEnvironmentVariable("License__PublicKey", TestLicense.PublicKey);
        Environment.SetEnvironmentVariable("Hosts__BaseDomain", baseDomain ?? string.Empty);
        Environment.SetEnvironmentVariable("AllowedHosts", "localhost;cantera.local;*.test.local");
        // IAM-09 is enforced in production; the unrelated suites opt out so they keep testing
        // what they were written for. The MFA tests turn it on explicitly.
        Environment.SetEnvironmentVariable("Auth__MfaRequiredForAdministrators", mfaRequired ? "true" : "false");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IClock>(_fixture.Clock);
            _configure?.Invoke(services);
        });
    }
}
