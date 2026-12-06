using System.Text.RegularExpressions;
using Cantera.Application.Abstractions;
using Cantera.Application.Exports;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Cantera.Infrastructure.Tenancy;

/// <summary>
/// TEN-07. The platform's export and delete: the first reuses the zip the administrator downloads,
/// the second removes the tenant's rows in reverse dependency order, its host, its storage prefix
/// and its audit rows. The audit trigger is disabled inside the deletion transaction and enabled
/// again before the commit; the on-premise tenant, the one the installation serves, cannot be deleted.
/// </summary>
public sealed partial class EfTenantLifecycle(
    CanteraDbContext db,
    ITenantBinder tenantBinder,
    ITenantExport export,
    IConfiguration configuration,
    IClock clock) : ITenantLifecycle
{
    public async Task<TenantExportFile> ExportAsync(string slug, CancellationToken cancellationToken)
    {
        var tenant = await FindAsync(slug, cancellationToken);

        tenantBinder.Bind(tenant.Id);
        var file = await export.CreateAsync(cancellationToken);

        return new TenantExportFile(file.Content, $"cantera-{tenant.Slug}-export.zip");
    }

    public async Task<TenantDeletion> DeleteAsync(
        string slug, string confirmation, CancellationToken cancellationToken)
    {
        var tenant = await FindAsync(slug, cancellationToken);

        if (!string.Equals((confirmation ?? string.Empty).Trim(), tenant.Slug, StringComparison.Ordinal))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "Deleting a tenant requires its slug as the confirmation.",
                field: "confirm");
        }

        if (string.Equals(configuration["Tenant:Slug"]?.Trim(), tenant.Slug, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "That is the on-premise tenant this installation serves; it cannot be deleted from here.");
        }

        var order = await DeletionOrderAsync(cancellationToken);
        var rows = 0;

        await using var transaction = await db.BeginTenantTransactionAsync(tenant.Id, cancellationToken);

        // The audit trigger is append-only. This transaction is the one exception, and the flag
        // dies with the commit: a request never sets it. The health logs follow the same rule.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"select set_config('app.allow_audit_delete', 'on', true)", cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"select set_config('app.allow_health_delete', 'on', true)", cancellationToken);

        foreach (var table in order)
        {
            if (!TableNamePattern().IsMatch(table))
            {
                throw new InvalidOperationException($"Unexpected table name in the catalogue: {table}");
            }

#pragma warning disable EF1002 // The name comes from information_schema and is validated above.
            rows += await db.Database.ExecuteSqlRawAsync(
                $"delete from \"{table}\" where tenant_id = @id",
                [new NpgsqlParameter("id", tenant.Id)],
                cancellationToken);
#pragma warning restore EF1002
        }

        rows += await db.Database.ExecuteSqlRawAsync(
            "delete from tenant where id = @id",
            [new NpgsqlParameter("id", tenant.Id)],
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var prefix = $"tenants/{tenant.Id:N}/";
        var root = Path.GetFullPath(
            configuration["Storage:Root"] is { Length: > 0 } configured
                ? configured
                : Path.Combine(AppContext.BaseDirectory, "storage"));
        var directory = Path.GetFullPath(Path.Combine(root, "tenants", tenant.Id.ToString("N")));

        if (directory.StartsWith(root, StringComparison.Ordinal) && Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }

        var logPath = Path.Combine(AppContext.BaseDirectory, "platform.log");
        File.AppendAllText(
            logPath,
            $"{clock.UtcNow:O} delete tenant={tenant.Slug} id={tenant.Id} rows={rows} storage={prefix}{Environment.NewLine}");

        return new TenantDeletion(tenant.Id, tenant.Slug, rows, prefix, logPath);
    }

    private async Task<Domain.Tenancy.Tenant> FindAsync(string slug, CancellationToken cancellationToken)
    {
        var normalized = (slug ?? string.Empty).Trim().ToLowerInvariant();

        if (normalized.Length == 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The tenant slug is required.", field: "slug");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"select set_config('app.tenant_slug', {normalized}, true)", cancellationToken);

        var tenant = await db.Tenants
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Slug == normalized, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return tenant ?? throw new DomainException(ErrorCodes.NotFound, "The tenant does not exist.");
    }

    /// <summary>
    /// Children before parents, computed from the catalogue: a hand-written list rots the first time
    /// a table is added, and this command has to delete every table the tenant owns.
    /// </summary>
    private async Task<IReadOnlyList<string>> DeletionOrderAsync(CancellationToken cancellationToken)
    {
        var tables = await db.Database
            .SqlQueryRaw<string>("""
                select table_name as "Value"
                  from information_schema.columns
                 where table_schema = 'public'
                   and column_name = 'tenant_id'
                   and table_name <> 'tenant'
                 order by table_name
                """)
            .ToListAsync(cancellationToken);

        var pairs = await db.Database
            .SqlQueryRaw<string>("""
                select conrelid::regclass::text || '|' || confrelid::regclass::text as "Value"
                  from pg_constraint
                 where contype = 'f'
                   and connamespace = 'public'::regnamespace
                   -- Cascade and set-null edges do not constrain the delete order: the parent
                   -- removal either takes the child row or clears the reference. Only no-action
                   -- and restrict edges force the child to go first.
                   and confdeltype in ('a', 'r')
                """)
            .ToListAsync(cancellationToken);

        var set = tables.ToHashSet(StringComparer.Ordinal);
        var parents = tables.ToDictionary(table => table, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        var children = tables.ToDictionary(table => table, _ => new List<string>(), StringComparer.Ordinal);

        foreach (var pair in pairs)
        {
            var parts = pair.Split('|');
            var child = Strip(parts[0]);
            var parent = Strip(parts[1]);

            if (!set.Contains(child) || !set.Contains(parent) || child == parent)
            {
                continue;
            }

            if (parents[child].Add(parent))
            {
                children[parent].Add(child);
            }
        }

        var queue = new Queue<string>(tables.Where(table => parents[table].Count == 0));
        var ordered = new List<string>(tables.Count);

        while (queue.Count > 0)
        {
            var parent = queue.Dequeue();
            ordered.Add(parent);

            foreach (var child in children[parent])
            {
                parents[child].Remove(parent);

                if (parents[child].Count == 0)
                {
                    queue.Enqueue(child);
                }
            }
        }

        if (ordered.Count != tables.Count)
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "The tenant tables form a dependency cycle; the deletion order cannot be computed.");
        }

        ordered.Reverse();
        return ordered;
    }

    private static string Strip(string table) =>
        table.StartsWith("public.", StringComparison.Ordinal) ? table["public.".Length..] : table;

    [GeneratedRegex("^[a-z_][a-z0-9_]*$")]
    private static partial Regex TableNamePattern();
}
