using Cantera.Infrastructure;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// S-11. The runtime pool keeps a margin below PostgreSQL max_connections (100 by default) and the
/// ceiling is configurable.
/// </summary>
public sealed class DatabasePoolTests
{
    [Fact]
    public void The_default_pool_is_below_the_postgres_connection_limit()
    {
        Assert.Equal(40, PoolSize(new Dictionary<string, string?>()));
    }

    [Fact]
    public void The_pool_size_can_be_configured()
    {
        Assert.Equal(12, PoolSize(new Dictionary<string, string?>
        {
            ["Database:MaxPoolSize"] = "12",
        }));
    }

    private static int PoolSize(Dictionary<string, string?> extra)
    {
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=localhost;Port=5432;Database=cantera;Username=cantera_app;Password=x",
            ["Auth:SigningKey"] = "test-signing-key-0123456789abcdef",
        };

        foreach (var pair in extra)
        {
            values[pair.Key] = pair.Value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddInfrastructure(configuration);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<CanteraDbContext>();
        var connection = new NpgsqlConnectionStringBuilder(db.Database.GetDbConnection().ConnectionString);

        return connection.MaxPoolSize;
    }
}
