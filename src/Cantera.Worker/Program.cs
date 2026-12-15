using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Application.Catalogs.Documents;
using Cantera.Application.Catalogs.Publications;
using Cantera.Application.Catalogs.Rejections;
using Cantera.Application.Interviews;
using Cantera.Application.Iam;
using Cantera.Application.Notifications;
using Cantera.Application.Offers;
using Cantera.Application.Org.Employees;
using Cantera.Application.Pipeline;
using Cantera.Application.Requests;
using Cantera.Application.Tenancy;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Iam;
using Cantera.Domain.Notifications;
using Cantera.Domain.Tenancy;
using Cantera.Infrastructure;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Npgsql;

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

if (options.BackfillEvents)
{
    await BackfillEventsAsync(options.Slug);
    return;
}

if (options.EnsureRuntimeRole)
{
    await EnsureRuntimeRoleAsync();
    return;
}

if (options.Migrate)
{
    await MigrateAsync();
    return;
}

if (options.Worker)
{
    await RunWorkerAsync(options.Slug);
    return;
}

if (options.Platform is { } platform)
{
    await RunPlatformAsync(platform);
    return;
}

Console.WriteLine("Cantera worker: no job is registered. Start the notification dispatcher with: --worker --slug <slug>");
Console.WriteLine("Provision a tenant with: --provision --slug <slug> --email <email> --password <password> [--host <hostname>]");
Console.WriteLine("Export a tenant with: --export-tenant <slug> [--output <zip>]");
Console.WriteLine("Delete a tenant with: --delete-tenant <slug> --confirm <slug>");
Console.WriteLine("Repair the catalogues of an existing tenant with: --seed-catalogues --slug <slug>");
Console.WriteLine("Create or refresh the runtime role with: --ensure-runtime-role (password in CANTERA_RUNTIME_PASSWORD)");
Console.WriteLine("Apply the pending migrations as the owner with: --migrate");

/// <summary>
/// T-106 and NOT-02. The outbox dispatcher: one scope per pass so the tenant binding and the
/// database connection are fresh, a short delay between passes, and a Ctrl+C that finishes the
/// row in flight instead of cutting the connection mid-send.
/// </summary>
static async Task RunWorkerAsync(string slug)
{
    var configuration = BuildConfiguration(slug);

    var services = new ServiceCollection();
    services.AddInfrastructure(configuration);
    // NFR-6.3: the same JSON console as the API, with the tenant in the scope.
    services.AddLogging(logging => logging.AddJsonConsole(options =>
    {
        options.IncludeScopes = true;
        options.UseUtcTimestamp = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    }));
    await using var provider = services.BuildServiceProvider();

    using var stopping = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        stopping.Cancel();
    };

    var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Cantera.Worker");
    using var tenantScope = logger.BeginScope(new Dictionary<string, object?> { ["tenant"] = slug });

    if (logger.IsEnabled(LogLevel.Information))
    {
        logger.LogInformation("Dispatching notifications for tenant {Tenant}.", slug);
    }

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
            var scheduled = await scope.ServiceProvider.GetRequiredService<ISendScheduledRequestsJob>()
                .RunAsync(stopping.Token);
            var closed = await scope.ServiceProvider.GetRequiredService<ICloseScheduledEmployeesJob>()
                .RunAsync(stopping.Token);
            var purged = await scope.ServiceProvider.GetRequiredService<IPurgeNotificationsJob>()
                .RunAsync(stopping.Token);
            var aged = await scope.ServiceProvider.GetRequiredService<Cantera.Application.Reports.IAgingAlertsJob>()
                .RunAsync(stopping.Token);
            var digest = await scope.ServiceProvider.GetRequiredService<Cantera.Application.Audit.IAuditDigestJob>()
                .RunAsync(stopping.Token);
            var processed = await outbox.DispatchAsync(stopping.Token);

            if (expired > 0 && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Expired {Count} offer(s).", expired);
            }

            if (swept > 0 && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Anonymized {Count} candidate(s) past retention.", swept);
            }

            if (scheduled > 0 && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Sent {Count} scheduled request(s).", scheduled);
            }

            if (closed > 0 && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Closed {Count} scheduled departure(s).", closed);
            }

            if (processed > 0 && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Dispatched {Count} notification(s).", processed);
            }

            if (purged > 0 && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Purged {Count} old notification(s).", purged);
            }

            if (aged > 0 && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Alerted {Count} overdue application(s).", aged);
            }

            if (digest.Created && logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Wrote signed audit digest for {Date} with {Count} entry(ies).",
                    digest.Date,
                    digest.EntryCount);
            }
        }
        catch (OperationCanceledException)
        {
            break;
        }
        catch (Exception failure)
        {
            if (logger.IsEnabled(LogLevel.Error))
            {
                logger.LogError(failure, "Worker pass failed.");
            }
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
    var configuration = BuildAdminConfiguration(slug);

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

    var eventKeys = await db.NotificationEvents.Select(row => row.Key).ToListAsync();
    var events = NotificationEventCatalog.FixedEvents
        .Where(row => !eventKeys.Contains(row.Key))
        .Select(row => new Cantera.Domain.Notifications.NotificationEvent
        {
            TenantId = tenantId,
            Key = row.Key,
            Label = row.Label,
            GroupName = row.Group,
            InApp = row.InApp,
            Email = row.Email,
            UpdatedAt = DateTimeOffset.UtcNow,
        })
        .ToList();

    db.PublicationChannels.AddRange(channels);
    db.DocumentTypes.AddRange(types);
    db.PipelineStages.AddRange(stages);
    db.RejectionReasons.AddRange(reasons);
    db.Competencies.AddRange(competencies);
    db.NotificationTemplates.AddRange(templates);
    db.NotificationEvents.AddRange(events);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();

    Console.WriteLine($"Tenant '{slug}': {channels.Count} channels, {types.Count} document types, {stages.Count} pipeline stages, {reasons.Count} rejection reasons, {competencies.Count} competencies, {templates.Count} templates and {events.Count} events added.");
}

/// <summary>
/// V2-097. Reconstructs the process events the old rows never wrote and prints how many it added.
/// </summary>
static async Task BackfillEventsAsync(string slug)
{
    var configuration = BuildConfiguration(slug);

    var services = new ServiceCollection();
    services.AddInfrastructure(configuration);
    await using var provider = services.BuildServiceProvider();

    await using var scope = provider.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<CanteraDbContext>();

    await using var transaction = await db.Database.BeginTransactionAsync();
    var tenantId = await db.BindTenantBySlugAsync(slug, CancellationToken.None);

    scope.ServiceProvider.GetRequiredService<ITenantBinder>().Bind(tenantId);

    var added = await scope.ServiceProvider.GetRequiredService<Cantera.Application.Audit.IProcessEventBackfill>()
        .RunAsync(CancellationToken.None);

    Console.WriteLine($"Tenant '{slug}': {added} process event(s) added.");
}

/// <summary>
/// G10. The installers call this before the service starts: it creates or refreshes
/// <c>cantera_app</c> with the runtime password and writes the connection string the API and the
/// worker use. The owner connection comes from <c>ConnectionStrings:Owner</c> (or <c>Default</c>)
/// in the environment, so only the installer and the administrative commands see it.
/// </summary>
static async Task EnsureRuntimeRoleAsync()
{
    var password = Environment.GetEnvironmentVariable("CANTERA_RUNTIME_PASSWORD");

    if (string.IsNullOrWhiteSpace(password))
    {
        throw new InvalidOperationException(
            "The runtime password is empty; set CANTERA_RUNTIME_PASSWORD before --ensure-runtime-role.");
    }

    var configuration = BuildAdminConfiguration("acme");
    var connection = configuration.GetConnectionString("Default");

    if (string.IsNullOrWhiteSpace(connection))
    {
        throw new InvalidOperationException(
            "ConnectionStrings__Default is not set. Export the owner connection before --ensure-runtime-role.");
    }

    var services = new ServiceCollection();
    services.AddInfrastructure(configuration);
    await using var provider = services.BuildServiceProvider();

    await using var scope = provider.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<CanteraDbContext>();

    await using var transaction = await db.Database.BeginTransactionAsync();

    // The password never travels in the statement: the parameter sets a transaction-local value
    // and the DO block reads it through current_setting, so utility statements can quote it.
    await db.Database.ExecuteSqlInterpolatedAsync(
        $"select set_config('app.runtime_password', {password}, true)");

    await db.Database.ExecuteSqlRawAsync(
        """
        do $$
        begin
          if not exists (select 1 from pg_roles where rolname = 'cantera_app') then
            execute format(
              'create role cantera_app login password %L nosuperuser nobypassrls nocreatedb nocreaterole',
              current_setting('app.runtime_password'));
          else
            execute format(
              'alter role cantera_app with login password %L nosuperuser nobypassrls nocreatedb nocreaterole',
              current_setting('app.runtime_password'));
          end if;

          execute format('grant connect on database %I to cantera_app', current_database());
          execute 'grant usage on schema public to cantera_app';
          execute 'grant select, insert, update, delete on all tables in schema public to cantera_app';
          execute 'grant usage, select on all sequences in schema public to cantera_app';
          execute 'alter default privileges in schema public grant select, insert, update, delete on tables to cantera_app';
          execute 'alter default privileges in schema public grant usage, select on sequences to cantera_app';
        end
        $$;
        """);

    await transaction.CommitAsync();

    var runtime = new NpgsqlConnectionStringBuilder(connection)
    {
        Username = "cantera_app",
        Password = password,
    };

    Console.WriteLine(runtime.ConnectionString);
}

/// <summary>
/// S-03. Applies the pending migrations with the owner connection, before the API service starts.
/// The API service itself is configured with the runtime role only, so the owner credential never
/// sits in the file the service account reads. The installer or the one-shot Compose job calls
/// this with the owner in the environment.
/// </summary>
static async Task MigrateAsync()
{
    var configuration = BuildAdminConfiguration("acme");

    if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")))
    {
        throw new InvalidOperationException(
            "ConnectionStrings__Owner is not set. Export the owner connection before --migrate.");
    }

    var services = new ServiceCollection();
    services.AddInfrastructure(configuration);
    await using var provider = services.BuildServiceProvider();

    await using var scope = provider.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<CanteraDbContext>();

    await db.Database.MigrateAsync();
    Console.WriteLine("Schema migrated.");
}

static async Task ProvisionAsync(ProvisionOptions provision)
{
    var baseConfiguration = BuildConfiguration(provision.Slug);
    var connection = string.IsNullOrWhiteSpace(provision.ConnectionString)
        ? baseConfiguration.GetConnectionString("Owner") ?? baseConfiguration.GetConnectionString("Default")
        : provision.ConnectionString;

    if (string.IsNullOrWhiteSpace(connection))
    {
        throw new InvalidOperationException(
            "ConnectionStrings__Default is not set. Export it or configure the package before provisioning.");
    }

    var configuration = new ConfigurationBuilder()
        .AddConfiguration(baseConfiguration)
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = connection,
            ["Tenant:Slug"] = provision.Slug,
        })
        .Build();

    var services = new ServiceCollection();
    services.AddInfrastructure(configuration);
    await using var provider = services.BuildServiceProvider();

    await using var scope = provider.CreateAsyncScope();
    var provisioner = scope.ServiceProvider.GetRequiredService<ITenantProvisioner>();

    var result = await provisioner.ProvisionAsync(
        new TenantProvisionRequest(
            provision.Slug,
            provision.Email,
            provision.Password,
            provision.FullName,
            provision.LegalName,
            provision.Host),
        CancellationToken.None);

    Console.WriteLine($"Tenant '{result.Slug}' provisioned with administrator {provision.Email.Trim().ToLowerInvariant()}.");
    Console.WriteLine($"Host: {result.Host ?? "none (on-premise)"}.");
    Console.WriteLine($"Storage prefix: {result.StoragePrefix}");
    Console.WriteLine($"Tenant id: {result.TenantId}");
}

static async Task RunPlatformAsync(PlatformOptions platform)
{
    var configuration = BuildAdminConfiguration(platform.Slug);

    if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")))
    {
        throw new InvalidOperationException(
            "ConnectionStrings__Default is not set. Export and delete need the installation database.");
    }

    var services = new ServiceCollection();
    services.AddInfrastructure(configuration);
    await using var provider = services.BuildServiceProvider();

    await using var scope = provider.CreateAsyncScope();
    var lifecycle = scope.ServiceProvider.GetRequiredService<ITenantLifecycle>();

    if (platform.Action == "export")
    {
        var file = await lifecycle.ExportAsync(platform.Slug, CancellationToken.None);
        var output = string.IsNullOrWhiteSpace(platform.Output) ? file.FileName : platform.Output!;

        await File.WriteAllBytesAsync(output, file.Content);
        Console.WriteLine($"Exported {file.FileName} to {output} ({file.Content.Length} bytes).");
        return;
    }

    var result = await lifecycle.DeleteAsync(
        platform.Slug, platform.Confirm ?? string.Empty, CancellationToken.None);

    Console.WriteLine(
        $"Deleted tenant '{result.Slug}' ({result.TenantId}): {result.RowsDeleted} rows, storage {result.StoragePrefix}.");
    Console.WriteLine($"Log: {result.LogPath}");
}

static IConfiguration BuildConfiguration(string? slug)
{
    var baseConfiguration = new ConfigurationBuilder()
        .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "..", "appsettings.Production.json"), optional: true)
        .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "..", "appsettings.json"), optional: true)
        .AddEnvironmentVariables()
        .Build();

    if (string.IsNullOrWhiteSpace(slug))
    {
        return baseConfiguration;
    }

    return new ConfigurationBuilder()
        .AddConfiguration(baseConfiguration)
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Tenant:Slug"] = slug,
        })
        .Build();
}

/// <summary>
/// Provisioning, the catalogue repair and the export/delete commands run before a tenant is bound:
/// they create schema, tenants or roles. When the package configures an owner connection they use
/// it, so the command is not stopped by the tenant policy; the dispatcher keeps the runtime role.
/// </summary>
static IConfiguration BuildAdminConfiguration(string slug)
{
    var baseConfiguration = BuildConfiguration(slug);
    var owner = baseConfiguration.GetConnectionString("Owner");

    if (string.IsNullOrWhiteSpace(owner))
    {
        return baseConfiguration;
    }

    return new ConfigurationBuilder()
        .AddConfiguration(baseConfiguration)
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = owner,
        })
        .Build();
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

    if (Value("--export-tenant") is { } export)
    {
        return new WorkerOptions(
            null, null, false, export,
            new PlatformOptions("export", export, null, Value("--output")));
    }

    if (Value("--delete-tenant") is { } delete)
    {
        return new WorkerOptions(
            null, null, false, delete,
            new PlatformOptions("delete", delete, Value("--confirm"), null));
    }

    if (arguments.Contains("--seed-catalogues"))
    {
        return new WorkerOptions(null, slug ?? "acme", false, slug ?? "acme");
    }

    if (arguments.Contains("--backfill-events"))
    {
        return new WorkerOptions(null, null, false, slug ?? "acme", BackfillEvents: true);
    }

    if (arguments.Contains("--ensure-runtime-role"))
    {
        return new WorkerOptions(null, null, false, slug ?? "acme", EnsureRuntimeRole: true);
    }

    if (arguments.Contains("--migrate"))
    {
        return new WorkerOptions(null, null, false, slug ?? "acme", Migrate: true);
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
            Host: Value("--host"),
            ConnectionString: Environment.GetEnvironmentVariable("ConnectionStrings__Default") ?? string.Empty),
        null,
        false,
        slug);
}

internal sealed record WorkerOptions(
    ProvisionOptions? Provision,
    string? SeedCatalogues,
    bool Worker,
    string Slug,
    PlatformOptions? Platform = null,
    bool BackfillEvents = false,
    bool EnsureRuntimeRole = false,
    bool Migrate = false);

internal sealed record PlatformOptions(string Action, string Slug, string? Confirm, string? Output);

internal sealed record ProvisionOptions(
    string Slug,
    string Email,
    string Password,
    string FullName,
    string LegalName,
    string? Host,
    string ConnectionString);



