using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cantera.Infrastructure.System;

/// <summary>
/// SYS-01 and TEN-06. Liveness answers without touching the database; readiness opens a
/// connection and runs <c>select 1</c> under a two-second ceiling, so a sick database is
/// distinguishable from a dead process. A probe that hangs is not a probe.
/// </summary>
public sealed class SystemProbe(CanteraDbContext db, IConfiguration configuration, ILogger<SystemProbe> logger)
{
    public async Task<bool> CanReachDatabaseAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var ceiling = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ceiling.CancelAfter(timeout);

        try
        {
            await db.Database.ExecuteSqlRawAsync("select 1", ceiling.Token);
            return true;
        }
        catch (Exception failure) when (failure is NpgsqlException or OperationCanceledException or InvalidOperationException)
        {
            logger.LogWarning(failure, "Readiness probe failed within {Timeout}.", timeout);
            return false;
        }
    }

    public async Task<SystemVersion> ReadVersionAsync(CancellationToken cancellationToken)
    {
        var tenant = configuration["Tenant:Slug"] ?? "unknown";
        var version = typeof(SystemProbe).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

        string migration;
        using var ceiling = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ceiling.CancelAfter(TimeSpan.FromSeconds(2));

        try
        {
            var applied = await db.Database.GetAppliedMigrationsAsync(ceiling.Token);
            migration = applied.LastOrDefault() ?? "none";
        }
        catch (Exception failure) when (failure is NpgsqlException or OperationCanceledException or InvalidOperationException)
        {
            // The version page is read during incidents, so it answers as fast as readiness
            // and says the schema could not be read instead of making the caller wait.
            logger.LogWarning(failure, "The applied migration could not be read.");
            migration = "unavailable";
        }

        return new SystemVersion(tenant, version, migration);
    }
}

/// <summary>What a support call needs from one URL: which install, which binary, which schema.</summary>
public sealed record SystemVersion(string Tenant, string Version, string Migration);
