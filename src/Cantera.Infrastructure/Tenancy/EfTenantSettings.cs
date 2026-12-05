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
public sealed class EfTenantSettings(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    ISecretProtector protector) : ITenantSettings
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
        settings.SmtpHost = update.SmtpHost;
        settings.SmtpPort = update.SmtpPort;
        settings.SmtpUser = update.SmtpUser;
        settings.SmtpSender = update.SmtpSender;
        settings.SmtpReplyTo = update.SmtpReplyTo;

        if (update.SmtpSecretSet)
        {
            settings.SmtpSecretEncrypted = update.SmtpSecretEncrypted;
        }

        settings.OidcIssuer = update.OidcIssuer;
        settings.OidcClientId = update.OidcClientId;

        if (update.OidcSecretSet)
        {
            settings.OidcSecretEncrypted = update.OidcSecretEncrypted;
        }

        tenant.LogoKey = update.LogoKey;

        await db.SaveChangesAsync(cancellationToken);

        var view = View(tenant, settings);

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    public async Task<SmtpConfiguration?> ReadSmtpAsync(CancellationToken cancellationToken)
    {
        // The outbox calls this inside its own tenant transaction; a second one is invalid there.
        await using var transaction = db.Database.CurrentTransaction is null
            ? await BeginAsync(cancellationToken)
            : null;

        var tenant = await db.Tenants.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == TenantId(), cancellationToken);
        var settings = await db.TenantSettings.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.TenantId == tenant.Id, cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        if (settings?.SmtpHost is not { } host
            || settings.SmtpPort is not { } port
            || settings.SmtpSender is not { } sender)
        {
            return null;
        }

        var secret = settings.SmtpSecretEncrypted is { Length: > 0 } encrypted
            ? protector.Unprotect(encrypted)
            : null;

        return new SmtpConfiguration(
            host,
            port,
            settings.SmtpUser,
            secret,
            sender,
            settings.SmtpReplyTo,
            tenant.LogoKey);
    }

    public async Task<OidcConfiguration?> ReadOidcAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var settings = await db.TenantSettings.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.TenantId == TenantId(), cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        if (settings?.OidcIssuer is not { Length: > 0 } issuer
            || settings.OidcClientId is not { Length: > 0 } clientId)
        {
            return null;
        }

        var secret = settings.OidcSecretEncrypted is { Length: > 0 } encrypted
            ? protector.Unprotect(encrypted)
            : null;

        return new OidcConfiguration(issuer, clientId, secret);
    }

    private static SettingsView View(Tenant tenant, TenantSetting? settings) => new(
        tenant.LegalName,
        tenant.Rfc,
        tenant.Timezone,
        tenant.Currency,
        settings?.OfferValidityDays ?? DefaultOfferValidity,
        settings?.RetentionMonths ?? DefaultRetention,
        settings?.SlaBusinessDays ?? DefaultSla,
        settings?.ApprovalLevels ?? DefaultApprovalLevels,
        settings?.SmtpHost,
        settings?.SmtpPort,
        settings?.SmtpUser,
        settings?.SmtpSender,
        settings?.SmtpReplyTo,
        settings?.SmtpSecretEncrypted is { Length: > 0 },
        tenant.LogoKey,
        settings?.OidcIssuer,
        settings?.OidcClientId,
        settings?.OidcSecretEncrypted is { Length: > 0 });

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
