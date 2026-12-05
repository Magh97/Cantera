using System.Collections.Concurrent;
using Cantera.Application.Tenancy;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Cantera.Infrastructure.Tenancy;

/// <summary>
/// TEN-07. Resolution happens before a session, so it cannot trust a token and must open its own
/// transaction: the host policy lets it read exactly the row whose host was set, and a subdomain is
/// resolved through the same slug lookup sign-in already uses. A host that resolves is cached for
/// five minutes; an unknown host is not, so a new tenant appears without waiting.
/// </summary>
public sealed class EfTenantResolver(CanteraDbContext db, IConfiguration configuration) : ITenantResolver
{
    private static readonly ConcurrentDictionary<string, (TenantIdentity Identity, DateTimeOffset Expires)> Cache = new();
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    public async Task<TenantIdentity?> ResolveAsync(string? host, CancellationToken cancellationToken)
    {
        var baseDomain = configuration["Hosts:BaseDomain"]?.Trim().Trim('.').ToLowerInvariant();
        var normalized = Normalize(host);

        if (string.IsNullOrEmpty(normalized))
        {
            return await FallbackAsync(baseDomain, cancellationToken);
        }

        if (Cache.TryGetValue(normalized, out var cached) && cached.Expires > DateTimeOffset.UtcNow)
        {
            return cached.Identity;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"select set_config('app.host', {normalized}, true)", cancellationToken);

        var row = await db.TenantHosts
            .AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.Host == normalized, cancellationToken);

        if (row is not null)
        {
            var identity = await ReadTenantAsync(row.TenantId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            if (identity is not null)
            {
                Cache[normalized] = (identity, DateTimeOffset.UtcNow.Add(Lifetime));
            }

            return identity;
        }

        if (string.IsNullOrEmpty(baseDomain))
        {
            // On-premise: no base domain, so every host name is the configured tenant.
            await transaction.CommitAsync(cancellationToken);
            return await FallbackAsync(baseDomain, cancellationToken);
        }

        var suffix = "." + baseDomain;

        if (normalized.EndsWith(suffix, StringComparison.Ordinal)
            && normalized.Length > suffix.Length)
        {
            var slug = normalized[..^suffix.Length];

            if (!slug.Contains('.', StringComparison.Ordinal))
            {
                Guid id;

                try
                {
                    id = await db.BindTenantBySlugAsync(slug, cancellationToken);
                }
                catch (InvalidOperationException)
                {
                    // A host under the base domain whose slug has no tenant is an unknown host,
                    // not a misconfiguration: the deployment serves many names and most are not ours.
                    await transaction.CommitAsync(cancellationToken);
                    return null;
                }

                var identity = await ReadTenantAsync(id, cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                if (identity is not null)
                {
                    Cache[normalized] = (identity, DateTimeOffset.UtcNow.Add(Lifetime));
                }

                return identity;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    private async Task<TenantIdentity?> FallbackAsync(string? baseDomain, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(baseDomain))
        {
            return null;
        }

        var slug = configuration["Tenant:Slug"]?.Trim().ToLowerInvariant();

        if (string.IsNullOrEmpty(slug))
        {
            return null;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var id = await db.BindTenantBySlugAsync(slug, cancellationToken);
        var identity = await ReadTenantAsync(id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return identity;
    }

    private async Task<TenantIdentity?> ReadTenantAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"select set_config('app.tenant_id', {tenantId.ToString("D")}, true)", cancellationToken);

        var tenant = await db.Tenants
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == tenantId, cancellationToken);

        return tenant is { Active: true } ? new TenantIdentity(tenant.Id, tenant.Slug) : null;
    }

    private static string? Normalize(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return null;
        }

        var value = host.Trim().TrimEnd('.').ToLowerInvariant();
        var colon = value.IndexOf(':', StringComparison.Ordinal);

        return colon > 0 ? value[..colon] : value;
    }
}
