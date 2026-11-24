using Cantera.Domain.Iam;
using Cantera.Domain.Tenancy;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Cantera.IntegrationTests;

/// <summary>
/// A real PostgreSQL 18 in a container, with the two roles a real installation has:
/// the owner that runs migrations, and the application role that every request uses.
/// The distinction is not decoration: a superuser bypasses row-level security even
/// with FORCE, so a test that queried as the owner would prove nothing.
///
/// The fixture seeds exactly what the 0.0.1 criterion names: two tenants in one
/// database, one user each.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private const string ApplicationRole = "cantera_app";
    private const string ApplicationPassword = "cantera_app";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public string OwnerConnectionString { get; private set; } = string.Empty;

    public string ApplicationConnectionString { get; private set; } = string.Empty;

    public Tenant Acme { get; private set; } = null!;

    public Tenant Globex { get; private set; } = null!;

    public CanteraDbContext CreateContext(string? connectionString = null)
    {
        var options = new DbContextOptionsBuilder<CanteraDbContext>()
            .UseNpgsql(connectionString ?? ApplicationConnectionString)
            .Options;

        return new CanteraDbContext(options);
    }

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        OwnerConnectionString = _container.GetConnectionString();

        await using (var owner = CreateContext(OwnerConnectionString))
        {
            await owner.Database.MigrateAsync();
        }

        await using (var connection = new NpgsqlConnection(OwnerConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"""
                create role {ApplicationRole} login password '{ApplicationPassword}' nosuperuser;
                grant usage on schema public to {ApplicationRole};
                grant select, insert, update, delete on all tables in schema public to {ApplicationRole};
                """, connection);
            await command.ExecuteNonQueryAsync();
        }

        ApplicationConnectionString = new NpgsqlConnectionStringBuilder(OwnerConnectionString)
        {
            Username = ApplicationRole,
            Password = ApplicationPassword,
        }.ConnectionString;

        Acme = await SeedTenantAsync("acme", "Acme, S.A. de C.V.", "ana@acme.test", "Ana Ruiz");
        Globex = await SeedTenantAsync("globex", "Globex, S.A. de C.V.", "beto@globex.test", "Beto Lara");
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    private async Task<Tenant> SeedTenantAsync(string slug, string legalName, string email, string fullName)
    {
        var tenant = new Tenant { Slug = slug, LegalName = legalName };

        await using var db = CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(tenant.Id);

        db.Tenants.Add(tenant);
        db.UserAccounts.Add(new UserAccount { TenantId = tenant.Id, Email = email, FullName = fullName });
        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        return tenant;
    }
}
