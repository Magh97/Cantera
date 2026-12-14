using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Documents;
using Cantera.Application.Catalogs.Publications;
using Cantera.Application.Catalogs.Rejections;
using Cantera.Application.Iam;
using Cantera.Application.Interviews;
using Cantera.Application.Pipeline;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Iam;
using Cantera.Domain.Tenancy;
using Cantera.Infrastructure;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Cantera.IntegrationTests;

/// <summary>
/// A real PostgreSQL 18 in a container, with the two roles a real installation has:
/// the owner that runs migrations, and the application role that every request uses.
/// The distinction is not decoration: a superuser bypasses row-level security even
/// with FORCE, so a test that queried as the owner would prove nothing.
///
/// The fixture seeds what the 0.0.1 criterion names: two tenants in one database, one
/// user each, plus a third tenant with a known credential so the sign-in tests never
/// touch the rows the isolation tests count.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string LoginSlug = "login";
    public const string LoginEmail = "admin@login.test";
    public const string LoginPassword = "Cantera.2026!";
    public const string SigningKey = "integration-tests-signing-key-0123456789abcdef";

    private const string ApplicationRole = "cantera_app";
    private const string ApplicationPassword = "cantera_app";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public string OwnerConnectionString { get; private set; } = string.Empty;

    public string ApplicationConnectionString { get; private set; } = string.Empty;

    public Tenant Acme { get; private set; } = null!;

    public Tenant Globex { get; private set; } = null!;

    public Tenant Login { get; private set; } = null!;

    /// <summary>A fourth tenant with no business rows, so the report tests can count exactly.</summary>
    public Tenant Reports { get; private set; } = null!;

    /// <summary>Movable clock: the fifteen-minute window is proved by moving time, not by waiting.</summary>
    public TestClock Clock { get; } = new();

    public CanteraDbContext CreateContext(string? connectionString = null)
    {
        var options = new DbContextOptionsBuilder<CanteraDbContext>()
            .UseNpgsql(connectionString ?? ApplicationConnectionString)
            .Options;

        return new CanteraDbContext(options);
    }

    /// <summary>Wires the real adapters against the container, with the test clock in place of the wall clock.</summary>
    public ServiceProvider BuildServices(string tenantSlug = LoginSlug, string? connectionString = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connectionString ?? ApplicationConnectionString,
                ["Tenant:Slug"] = tenantSlug,
                ["Auth:SigningKey"] = SigningKey,
                ["Auth:AccessTokenMinutes"] = "480",
                ["Auth:RefreshTokenDays"] = "30",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(configuration);
        services.AddSingleton<IClock>(Clock);
        services.AddScoped<Cantera.Application.Iam.Login.LoginHandler>();
        services.AddScoped<Cantera.Application.Iam.Refresh.RefreshSessionHandler>();

        return services.BuildServiceProvider();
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
        Login = await SeedTenantAsync(LoginSlug, "Login, S.A. de C.V.", LoginEmail, "Administrador", LoginPassword);
        Reports = await SeedTenantAsync("reports", "Reports, S.A. de C.V.", "reports@reports.test", "Reports");
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    /// <summary>Creates one more account with a usable password, so each test owns its own state.</summary>
    public async Task<UserAccount> CreateUserAsync(string email, string password, params string[] roleKeys)
    {
        await using var provider = BuildServices();
        await using var scope = provider.CreateAsyncScope();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        var user = new UserAccount
        {
            TenantId = Login.Id,
            Email = email.ToLowerInvariant(),
            FullName = email,
            PasswordHash = await hasher.HashAsync(password),
        };

        await using var db = CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(Login.Id);
        db.UserAccounts.Add(user);

        if (roleKeys.Length > 0)
        {
            var roles = await db.Roles
                .Where(role => roleKeys.Contains(role.Key))
                .Select(role => role.Id)
                .ToListAsync();

            if (roles.Count != roleKeys.Length)
            {
                throw new InvalidOperationException("A requested role was not seeded for this tenant.");
            }

            foreach (var roleId in roles)
            {
                db.UserRoles.Add(new UserRole { TenantId = Login.Id, UserId = user.Id, RoleId = roleId });
            }
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return user;
    }

    /// <summary>Removes every role from an account, the way a demotion will in V0.1.</summary>
    public async Task RemoveRolesAsync(Guid userId)
    {
        await using var db = CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(Login.Id);

        await db.UserRoles
            .Where(userRole => userRole.UserId == userId)
            .ExecuteDeleteAsync();

        await transaction.CommitAsync();
    }

    /// <summary>Deactivates an account the way IAM-06 will: the next request must stop working.</summary>
    public async Task DeactivateAsync(string email)
    {
        await using var db = CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(Login.Id);

        var user = await db.UserAccounts.SingleAsync(account => account.Email == email);
        user.Active = false;
        await db.SaveChangesAsync();

        await transaction.CommitAsync();
    }

    /// <summary>Reads one account as the application role, inside a tenant transaction.</summary>
    public async Task<UserAccount?> ReadUserAsync(string email)
    {
        await using var db = CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(Login.Id);

        var user = await db.UserAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.Email == email);

        await transaction.CommitAsync();
        return user;
    }

    /// <summary>Reads the refresh tokens of the login tenant, to prove only the hash was written.</summary>
    public async Task<IReadOnlyList<RefreshToken>> ReadRefreshTokensAsync()
    {
        await using var db = CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(Login.Id);

        var tokens = await db.RefreshTokens.AsNoTracking().ToListAsync();

        await transaction.CommitAsync();
        return tokens;
    }

    private async Task<Tenant> SeedTenantAsync(string slug, string legalName, string email, string fullName, string? password = null)
    {
        var tenant = new Tenant { Slug = slug, LegalName = legalName };

        string? hash = null;
        if (password is not null)
        {
            await using var provider = BuildServices();
            await using var scope = provider.CreateAsyncScope();
            hash = await scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashAsync(password);
        }

        var user = new UserAccount
        {
            TenantId = tenant.Id,
            Email = email,
            FullName = fullName,
            PasswordHash = hash,
        };

        var roles = RoleCatalog.FixedRoles
            .Select(role => new Role { TenantId = tenant.Id, Key = role.Key, Name = role.Name, Fixed = true })
            .ToList();

        await using var db = CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(tenant.Id);

        db.Tenants.Add(tenant);
        db.UserAccounts.Add(user);
        db.Roles.AddRange(roles);
        db.DocumentTypes.AddRange(DocumentCatalog.FixedTypes
            .Select(type => new DocumentType { TenantId = tenant.Id, Key = type.Key, Name = type.Name, IsBuiltin = true }));
        db.PublicationChannels.AddRange(PublicationCatalog.FixedChannels
            .Select(channel => new PublicationChannel { TenantId = tenant.Id, Key = channel.Key, Name = channel.Name, IsBuiltin = true }));
        db.PipelineStages.AddRange(PipelineCatalog.StagesFor(tenant.Id));
        db.RejectionReasons.AddRange(RejectionCatalog.FixedReasons
            .Select(reason => new Cantera.Domain.Pipeline.RejectionReason { TenantId = tenant.Id, Key = reason.Key, Name = reason.Name, Builtin = true }));
        db.Competencies.AddRange(CompetencyCatalog.FixedCompetencies
            .Select(competency => new Cantera.Domain.Interviews.Competency
            {
                TenantId = tenant.Id,
                Key = competency.Key,
                Name = competency.Name,
                Weight = competency.Weight,
                Position = competency.Position,
            }));

        var health = Cantera.Application.Health.HealthCatalog.Default(tenant.Id, DateTimeOffset.UtcNow);
        db.HealthQuestionnaires.Add(health.Questionnaire);
        db.HealthQuestions.AddRange(health.Questions);
        db.HealthOptions.AddRange(health.Options);
        db.HealthRules.AddRange(health.Rules);

        await db.SaveChangesAsync();

        if (password is not null)
        {
            db.UserRoles.Add(new UserRole
            {
                TenantId = tenant.Id,
                UserId = user.Id,
                RoleId = roles.Single(role => role.Key == RoleKeys.Administrator).Id,
            });
            await db.SaveChangesAsync();
        }

        await transaction.CommitAsync();

        return tenant;
    }
}

/// <summary>A clock a test can move, so the lockout window is a measurement and not a wait.</summary>
public sealed class TestClock : IClock
{
    /// <summary>
    /// Starts at the real instant, not at a fixed date: a token minted an hour in the past
    /// would be rejected by the bearer validation before the test proved anything.
    /// </summary>
    public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;

    public void Advance(TimeSpan by) => UtcNow = UtcNow.Add(by);
}


