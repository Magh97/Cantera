using Cantera.Application.Abstractions;
using Cantera.Application.Audit;
using Cantera.Application.Candidates;
using Cantera.Application.Notifications;
using Cantera.Application.Offers;
using Cantera.Application.Org.Employees;
using Cantera.Application.Pipeline;
using Cantera.Application.Requests;
using Cantera.Application.Reports;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;


internal sealed record WorkerLoopSettings(string Slug);

internal sealed class WorkerLoopService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger _logger;
    private readonly string _slug;

    public WorkerLoopService(
        IServiceScopeFactory scopeFactory, ILoggerFactory loggerFactory, WorkerLoopSettings settings)
    {
        _scopeFactory = scopeFactory;
        _logger = loggerFactory.CreateLogger("Cantera.Worker");
        _slug = settings.Slug;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var tenantScope = _logger.BeginScope(new Dictionary<string, object?> { ["tenant"] = _slug });

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Dispatching notifications for tenant {Tenant}.", _slug);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CanteraDbContext>();

                // Resolving the tenant needs a transaction because the policy that allows the slug
                // lookup is bound to one. It closes before the passes open their own, since the
                // outbox sends each row in a separate transaction.
                Guid tenantId;

                await using (var binding = await db.Database.BeginTransactionAsync(stoppingToken))
                {
                    tenantId = await db.BindTenantBySlugAsync(_slug, stoppingToken);
                    await binding.CommitAsync(stoppingToken);
                }

                scope.ServiceProvider.GetRequiredService<ITenantBinder>().Bind(tenantId);

                var outbox = scope.ServiceProvider.GetRequiredService<INotificationOutbox>();
                var expired = await scope.ServiceProvider.GetRequiredService<IExpireOffersJob>()
                    .RunAsync(stoppingToken);
                var swept = await scope.ServiceProvider.GetRequiredService<IRetentionSweepJob>()
                    .RunAsync(stoppingToken);
                var scheduled = await scope.ServiceProvider.GetRequiredService<ISendScheduledRequestsJob>()
                    .RunAsync(stoppingToken);
                var closed = await scope.ServiceProvider.GetRequiredService<ICloseScheduledEmployeesJob>()
                    .RunAsync(stoppingToken);
                var purged = await scope.ServiceProvider.GetRequiredService<IPurgeNotificationsJob>()
                    .RunAsync(stoppingToken);
                var aged = await scope.ServiceProvider.GetRequiredService<Cantera.Application.Reports.IAgingAlertsJob>()
                    .RunAsync(stoppingToken);
                var digest = await scope.ServiceProvider.GetRequiredService<Cantera.Application.Audit.IAuditDigestJob>()
                    .RunAsync(stoppingToken);
                var processed = await outbox.DispatchAsync(stoppingToken);

                if (expired > 0 && _logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation("Expired {Count} offer(s).", expired);
                }

                if (swept > 0 && _logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation("Anonymized {Count} candidate(s) past retention.", swept);
                }

                if (scheduled > 0 && _logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation("Sent {Count} scheduled request(s).", scheduled);
                }

                if (closed > 0 && _logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation("Closed {Count} scheduled departure(s).", closed);
                }

                if (processed > 0 && _logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation("Dispatched {Count} notification(s).", processed);
                }

                if (purged > 0 && _logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation("Purged {Count} old notification(s).", purged);
                }

                if (aged > 0 && _logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation("Alerted {Count} overdue application(s).", aged);
                }

                if (digest.Created && _logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation(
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
                if (_logger.IsEnabled(LogLevel.Error))
                {
                    _logger.LogError(failure, "Worker pass failed.");
                }
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}

