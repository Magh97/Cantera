using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Documents;
using Cantera.Application.Catalogs.Publications;
using Cantera.Application.Iam;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Iam;
using Cantera.Domain.Tenancy;
using Cantera.Infrastructure;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

// The worker is the same binary started with --worker (ARCHITECTURE.md section 2). Until
// T-010 schedules a job, the only thing it runs is the provisioning seed, which T-005
// needs to make sign-in testable by hand. TEN-07 owns the real command.
var options = Parse(args);

if (options.Provision is not null)
{
    await ProvisionAsync(options.Provision);
    return;
}

Console.WriteLine("Cantera worker: no job is registered yet. T-010 schedules the first one.");
Console.WriteLine("Provision a tenant with: --provision --slug <slug> --email <email> --password <password>");

static async Task ProvisionAsync(ProvisionOptions provision)
{
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = provision.ConnectionString,
            ["Tenant:Slug"] = provision.Slug,
        })
        .Build();

    if (string.IsNullOrWhiteSpace(provision.ConnectionString))
    {
        throw new InvalidOperationException(
            "ConnectionStrings__Default is not set. Export it before running the provisioning seed.");
    }

    var services = new ServiceCollection();
    services.AddInfrastructure(configuration);
    await using var provider = services.BuildServiceProvider();

    await using var scope = provider.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<CanteraDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

    await db.Database.MigrateAsync();

    var tenant = new Tenant { Slug = provision.Slug, LegalName = provision.LegalName };
    var administrator = new UserAccount
    {
        TenantId = tenant.Id,
        Email = provision.Email.Trim().ToLowerInvariant(),
        FullName = provision.FullName,
        PasswordHash = await hasher.HashAsync(provision.Password),
    };

    // Every tenant is born with the five fixed roles (SCHEMA.md section 6) and the first
    // administrator holds Administrador, otherwise nobody could authorize anything.
    var roles = RoleCatalog.FixedRoles
        .Select(role => new Role { TenantId = tenant.Id, Key = role.Key, Name = role.Name, Fixed = true })
        .ToList();

    await using var transaction = await db.BeginTenantTransactionAsync(tenant.Id);
    db.Tenants.Add(tenant);
    db.UserAccounts.Add(administrator);
    db.Roles.AddRange(roles);

    // TPL-07: the four channels every tenant is born with.
    var channels = PublicationCatalog.FixedChannels
        .Select(channel => new PublicationChannel { TenantId = tenant.Id, Key = channel.Key, Name = channel.Name, IsBuiltin = true })
        .ToList();
    db.PublicationChannels.AddRange(channels);

    // TPL-10: the six hiring document types.
    var documentTypes = DocumentCatalog.FixedTypes
        .Select(type => new DocumentType { TenantId = tenant.Id, Key = type.Key, Name = type.Name, IsBuiltin = true })
        .ToList();
    db.DocumentTypes.AddRange(documentTypes);
    await db.SaveChangesAsync();

    var administratorRole = roles.Single(role => role.Key == RoleKeys.Administrator);
    db.UserRoles.Add(new UserRole
    {
        TenantId = tenant.Id,
        UserId = administrator.Id,
        RoleId = administratorRole.Id,
    });
    await db.SaveChangesAsync();
    await transaction.CommitAsync();

    Console.WriteLine($"Tenant '{tenant.Slug}' provisioned with administrator {administrator.Email}.");
    Console.WriteLine($"Roles seeded: {string.Join(", ", roles.Select(role => role.Key))}.");
    Console.WriteLine($"Channels seeded: {string.Join(", ", channels.Select(channel => channel.Key))}.");
    Console.WriteLine($"Tenant id: {tenant.Id}");
}

static WorkerOptions Parse(string[] arguments)
{
    string? Value(string name)
    {
        var index = Array.IndexOf(arguments, name);
        return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
    }

    var slug = Value("--slug");
    var email = Value("--email");
    var password = Value("--password");

    if (slug is null || email is null || password is null)
    {
        return new WorkerOptions(null);
    }

    return new WorkerOptions(new ProvisionOptions(
        Slug: slug,
        Email: email,
        Password: password,
        FullName: Value("--name") ?? "Administrador",
        LegalName: Value("--legal-name") ?? slug,
        ConnectionString: Environment.GetEnvironmentVariable("ConnectionStrings__Default") ?? string.Empty));
}

internal sealed record WorkerOptions(ProvisionOptions? Provision);

internal sealed record ProvisionOptions(
    string Slug,
    string Email,
    string Password,
    string FullName,
    string LegalName,
    string ConnectionString);



