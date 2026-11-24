using Cantera.Domain.Audit;
using Cantera.Domain.Iam;
using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cantera.Infrastructure.Persistence;

/// <summary>
/// The single context of the modular monolith. A handler uses it directly: no
/// repository over EF and no unit of work beyond the transaction (SCAFFOLD.md 5).
/// Tenant isolation is a database guarantee first (RLS) and an explicit filter
/// second (NFR-4.4); this context does not hide the query.
/// </summary>
public sealed class CanteraDbContext(DbContextOptions<CanteraDbContext> options) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantSetting> TenantSettings => Set<TenantSetting>();

    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    /// <summary>
    /// Opens a transaction and binds it to one tenant with <c>set_config(..., true)</c>,
    /// the <c>set local</c> equivalent. The binding dies with the transaction, so a
    /// connection returned to the pool without a tenant reads zero rows.
    /// </summary>
    public async Task<IDbContextTransaction> BeginTenantTransactionAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var transaction = await Database.BeginTransactionAsync(cancellationToken);
        await Database.ExecuteSqlInterpolatedAsync(
            $"select set_config('app.tenant_id', {tenantId.ToString("D")}, true)",
            cancellationToken);
        return transaction;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CanteraDbContext).Assembly);
    }
}
