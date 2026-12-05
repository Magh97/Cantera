using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Application.Catalogs.Documents;
using Cantera.Application.Catalogs.Publications;
using Cantera.Application.Catalogs.Rejections;
using Cantera.Application.Interviews;
using Cantera.Application.Iam;
using Cantera.Application.Notifications;
using Cantera.Application.Offers;
using Cantera.Application.Pipeline;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Iam;
using Cantera.Domain.Notifications;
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

if (options.SeedCatalogues is { } catalogues)
{
    await SeedCataloguesAsync(catalogues);
    return;
}

if (options.Worker)
{
    await RunWorkerAsync(options.Slug);
    return;
}

Console.WriteLine("Cantera worker: no job is registered. Start the notification dispatcher with: --worker --slug <slug>");
Console.WriteLine("Provision a tenant with: --provision --slug <slug> --email <email> --password <password>");
Console.WriteLine("Repair the catalogues of an existing tenant with: --seed-catalogues --slug <slug>");

/// <summary>
/// T-106 and NOT-02. The outbox dispatcher: one scope per pass so the tenant binding and the
/// database connection are fresh, a short delay between passes, and a Ctrl+C that finishes the
/// row in flight instead of cutting the connection mid-send.
/// </summary>
static async Task RunWorkerAsync(string slug)
{
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = Environment.GetEnvironmentVariable("ConnectionStrings__Default"),
            ["Tenant:Slug"] = slug,
            ["Auth:SigningKey"] = Environment.GetEnvironmentVariable("Auth__SigningKey"),
            ["Secrets:Key"] = Environment.GetEnvironmentVariable("Secrets__Key"),
            ["Storage:Root"] = Environment.GetEnvironmentVariable("Storage__Root"),
        })
        .Build();

    var services = new ServiceCollection();
    services.AddInfrastructure(configuration);
    await using var provider = services.BuildServiceProvider();

    using var stopping = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        stopping.Cancel();
    };

    Console.WriteLine($"Cantera worker: dispatching notifications for tenant '{slug}'.");

    while (!stopping.IsCancellationRequested)
    {
        try
        {
            await using var scope = provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CanteraDbContext>();

            // Resolving the tenant needs a transaction because the policy that allows the slug
            // lookup is bound to one. It closes before the passes open their own, since the
            // outbox sends each row in a separate transaction.
            Guid tenantId;

            await using (var binding = await db.Database.BeginTransactionAsync(stopping.Token))
            {
                tenantId = await db.BindTenantBySlugAsync(slug, stopping.Token);
                await binding.CommitAsync(stopping.Token);
            }

            scope.ServiceProvider.GetRequiredService<ITenantBinder>().Bind(tenantId);

            var outbox = scope.ServiceProvider.GetRequiredService<INotificationOutbox>();
            var expired = await scope.ServiceProvider.GetRequiredService<IExpireOffersJob>()
                .RunAsync(stopping.Token);
            var swept = await scope.ServiceProvider.GetRequiredService<IRetentionSweepJob>()
                .RunAsync(stopping.Token);
            var processed = await outbox.DispatchAsync(stopping.Token);

            if (expired > 0)
            {
                Console.WriteLine($"{DateTimeOffset.UtcNow:O} expired {expired} offer(s).");
            }

            if (swept > 0)
            {
                Console.WriteLine($"{DateTimeOffset.UtcNow:O} anonymized {swept} candidate(s) past retention.");
            }

            if (processed > 0)
            {
                Console.WriteLine($"{DateTimeOffset.UtcNow:O} dispatched {processed} notification(s).");
            }
        }
        catch (OperationCanceledException)
        {
            break;
        }
        catch (Exception failure)
        {
            Console.Error.WriteLine($"{DateTimeOffset.UtcNow:O} worker error: {failure.Message}");
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stopping.Token);
        }
        catch (OperationCanceledException)
        {
            break;
        }
    }
}

/// <summary>
/// TPL-07 and TPL-10, repaired. A tenant provisioned before the channel and document catalogues
/// existed never gets them, and provisioning refuses to run twice on purpose. This command fills
/// what is missing and leaves what is there, so an old installation becomes whole without touching
/// a single business row.
/// </summary>
static async Task SeedCataloguesAsync(string slug)
{
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = Environment.GetEnvironmentVariable("ConnectionStrings__Default"),
            ["Tenant:Slug"] = slug,
        })
        .Build();

    var services = new ServiceCollection();
    services.AddInfrastructure(configuration);
    await using var provider = services.BuildServiceProvider();

    await using var scope = provider.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<CanteraDbContext>();

    await db.Database.MigrateAsync();

    await using var transaction = await db.Database.BeginTransactionAsync();
    var tenantId = await db.BindTenantBySlugAsync(slug, CancellationToken.None);

    var channelKeys = await db.PublicationChannels.Select(channel => channel.Key).ToListAsync();
    var typeKeys = await db.DocumentTypes.Select(type => type.Key).ToListAsync();
    var stageKeys = await db.PipelineStages.Select(stage => stage.Key).ToListAsync();
    var reasonKeys = await db.RejectionReasons.Select(reason => reason.Key).ToListAsync();
    var competencyKeys = await db.Competencies.Select(competency => competency.Key).ToListAsync();
    var templateKeys = await db.NotificationTemplates.Select(template => template.Key).ToListAsync();

    var channels = PublicationCatalog.FixedChannels
        .Where(channel => !channelKeys.Contains(channel.Key))
        .Select(channel => new PublicationChannel { TenantId = tenantId, Key = channel.Key, Name = channel.Name, IsBuiltin = true })
        .ToList();

    var types = DocumentCatalog.FixedTypes
        .Where(type => !typeKeys.Contains(type.Key))
        .Select(type => new DocumentType { TenantId = tenantId, Key = type.Key, Name = type.Name, IsBuiltin = true })
        .ToList();

    var stages = PipelineCatalog.StagesFor(tenantId)
        .Where(stage => !stageKeys.Contains(stage.Key))
        .ToList();

    var reasons = RejectionCatalog.FixedReasons
        .Where(reason => !reasonKeys.Contains(reason.Key))
        .Select(reason => new Cantera.Domain.Pipeline.RejectionReason { TenantId = tenantId, Key = reason.Key, Name = reason.Name, Builtin = true })
        .ToList();

    var competencies = CompetencyCatalog.FixedCompetencies
        .Where(competency => !competencyKeys.Contains(competency.Key))
        .Select(competency => new Cantera.Domain.Interviews.Competency
        {
            TenantId = tenantId,
            Key = competency.Key,
            Name = competency.Name,
            Weight = competency.Weight,
            Position = competency.Position,
        })
        .ToList();

    var templates = NotificationCatalog.FixedTemplates
        .Where(template => !templateKeys.Contains(template.Key))
        .Select(template => new NotificationTemplate
        {
            TenantId = tenantId,
            Key = template.Key,
            Locale = NotificationKeys.DefaultLocale,
            Subject = template.Subject,
            Body = template.Body,
        })
        .ToList();

    db.PublicationChannels.AddRange(channels);
    db.DocumentTypes.AddRange(types);
    db.PipelineStages.AddRange(stages);
    db.RejectionReasons.AddRange(reasons);
    db.Competencies.AddRange(competencies);
    db.NotificationTemplates.AddRange(templates);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();

    Console.WriteLine($"Tenant '{slug}': {channels.Count} channels, {types.Count} document types, {stages.Count} pipeline stages, {reasons.Count} rejection reasons, {competencies.Count} competencies and {templates.Count} templates added.");
}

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

    // PIP-01: the eight stages every tenant is born with, so the first application has a column.
    var stages = PipelineCatalog.StagesFor(tenant.Id);
    db.PipelineStages.AddRange(stages);

    // PIP-07: the six rejection reasons, adjustable by the tenant afterwards.
    var reasons = RejectionCatalog.FixedReasons
        .Select(reason => new Cantera.Domain.Pipeline.RejectionReason { TenantId = tenant.Id, Key = reason.Key, Name = reason.Name, Builtin = true })
        .ToList();
    db.RejectionReasons.AddRange(reasons);

    // ITV-04: the five competencies with weights summing to 1.
    var competencies = CompetencyCatalog.FixedCompetencies
        .Select(competency => new Cantera.Domain.Interviews.Competency
        {
            TenantId = tenant.Id,
            Key = competency.Key,
            Name = competency.Name,
            Weight = competency.Weight,
            Position = competency.Position,
        })
        .ToList();
    db.Competencies.AddRange(competencies);

    // NOT-01: the templates every tenant is born with.
    db.NotificationTemplates.AddRange(NotificationCatalog.FixedTemplates.Select(template => new NotificationTemplate
    {
        TenantId = tenant.Id,
        Key = template.Key,
        Locale = NotificationKeys.DefaultLocale,
        Subject = template.Subject,
        Body = template.Body,
    }));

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
    Console.WriteLine($"Pipeline stages seeded: {string.Join(", ", stages.Select(stage => stage.Key))}.");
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

    if (arguments.Contains("--seed-catalogues"))
    {
        return new WorkerOptions(null, slug ?? "acme", false, slug ?? "acme");
    }

    if (arguments.Contains("--worker"))
    {
        return new WorkerOptions(null, null, true, slug ?? "acme");
    }

    if (slug is null || email is null || password is null)
    {
        return new WorkerOptions(null, null, false, slug ?? "acme");
    }

    return new WorkerOptions(
        new ProvisionOptions(
            Slug: slug,
            Email: email,
            Password: password,
            FullName: Value("--name") ?? "Administrador",
            LegalName: Value("--legal-name") ?? slug,
            ConnectionString: Environment.GetEnvironmentVariable("ConnectionStrings__Default") ?? string.Empty),
        null,
        false,
        slug);
}

internal sealed record WorkerOptions(
    ProvisionOptions? Provision, string? SeedCatalogues, bool Worker, string Slug);

internal sealed record ProvisionOptions(
    string Slug,
    string Email,
    string Password,
    string FullName,
    string LegalName,
    string ConnectionString);



