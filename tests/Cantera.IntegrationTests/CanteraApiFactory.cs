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

    public CanteraApiFactory(PostgresFixture fixture, string? connectionString = null)
    {
        _fixture = fixture;

        Environment.SetEnvironmentVariable(
            "ConnectionStrings__Default",
            connectionString ?? fixture.ApplicationConnectionString);
        Environment.SetEnvironmentVariable("Tenant__Slug", PostgresFixture.LoginSlug);
        Environment.SetEnvironmentVariable("Auth__SigningKey", PostgresFixture.SigningKey);
        Environment.SetEnvironmentVariable("Database__MigrateOnStart", "false");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureTestServices(services => services.AddSingleton<IClock>(_fixture.Clock));
    }
}
