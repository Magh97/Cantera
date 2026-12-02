using Cantera.Application.Abstractions;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Cantera.Domain.Tenancy;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cantera.Infrastructure.Tenancy;

/// <summary>
/// The tenant row and its settings row, read together because they are one screen. The settings
/// row is created on first write: a tenant that never opened the screen still has defaults from
/// the table definition, and inventing them here would be a second source of truth.
/// </summary>
public sealed class EfTenantSettings(CanteraDbContext db, ICurrentTenant currentTenant) : ITenantSettings
{
    public async Task<SettingsView> ReadAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var tenant = await db.Tenants.AsNoTracking().SingleAsync(candidate => candidate.Id == TenantId(), cancellationToken);
        var settings = await db.TenantSettings.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.TenantId == tenant.Id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return View(tenant, settings);
    }

    public async Task<SettingsView> UpdateAsync(SettingsUpdate update, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var tenant = await db.Tenants.SingleAsync(candidate => candidate.Id == TenantId(), cancellationToken);
        var settings = await db.TenantSettings.SingleOrDefaultAsync(candidate => candidate.TenantId == tenant.Id, cancellationToken);

        if (settings is null)
        {
            settings = new TenantSetting { TenantId = tenant.Id };
            db.TenantSettings.Add(settings);
        }

        tenant.LegalName = update.LegalName;
        tenant.Rfc = update.Rfc;
        tenant.Timezone = update.Timezone;
        tenant.Currency = update.Currency;

        settings.OfferValidityDays = update.OfferValidityDays;
        settings.RetentionMonths = update.RetentionMonths;
        settings.SlaBusinessDays = update.SlaBusinessDays;
        settings.ApprovalLevels = update.ApprovalLevels;

        await db.SaveChangesAsync(cancellationToken);

        var view = View(tenant, settings);

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    private static SettingsView View(Tenant tenant, TenantSetting? settings) => new(
        tenant.LegalName,
        tenant.Rfc,
        tenant.Timezone,
        tenant.Currency,
        settings?.OfferValidityDays ?? DefaultOfferValidity,
        settings?.RetentionMonths ?? DefaultRetention,
        settings?.SlaBusinessDays ?? DefaultSla,
        settings?.ApprovalLevels ?? DefaultApprovalLevels);

    // The same numbers the table declares as defaults, named once so a missing row reads the same
    // as a row nobody edited.
    private const short DefaultOfferValidity = 5;
    private const short DefaultRetention = 24;
    private const short DefaultSla = 5;
    private const short DefaultApprovalLevels = 2;

    private Guid TenantId() =>
        currentTenant.TenantId ?? throw new InvalidOperationException("Settings live inside a tenant; none is bound.");

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(TenantId(), cancellationToken);

        return transaction;
    }
}
