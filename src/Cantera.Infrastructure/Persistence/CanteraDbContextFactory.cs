using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Cantera.Infrastructure.Persistence;

/// <summary>
/// Lets <c>dotnet ef</c> build the context without starting the API. The connection
/// string comes from <c>CANTERA_DB</c>; the fallback is the local development database
/// created by <c>scripts/dev-db.ps1</c>, and it is never used at runtime.
/// </summary>
internal sealed class CanteraDbContextFactory : IDesignTimeDbContextFactory<CanteraDbContext>
{
    private const string DevelopmentConnection =
        "Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera";

    public CanteraDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("CANTERA_DB") ?? DevelopmentConnection;

        var options = new DbContextOptionsBuilder<CanteraDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new CanteraDbContext(options);
    }
}
