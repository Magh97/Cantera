using Cantera.Application.Abstractions;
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

    await using var transaction = await db.BeginTenantTransactionAsync(tenant.Id);
    db.Tenants.Add(tenant);
    db.UserAccounts.Add(administrator);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();

    Console.WriteLine($"Tenant '{tenant.Slug}' provisioned with administrator {administrator.Email}.");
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
