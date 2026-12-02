using Cantera.Application.Primitives;
using Cantera.Domain.Common;

namespace Cantera.Application.Tenancy;

public sealed record SettingsView(
    string LegalName,
    string? Rfc,
    string Timezone,
    string Currency,
    short OfferValidityDays,
    short RetentionMonths,
    short SlaBusinessDays,
    short ApprovalLevels);

/// <summary>The three states of a field, straight from the request.</summary>
public sealed record SettingsPatch(
    Patch<string> LegalName,
    Patch<string?> Rfc,
    Patch<string> Timezone,
    Patch<string> Currency,
    Patch<short> OfferValidityDays,
    Patch<short> RetentionMonths,
    Patch<short> SlaBusinessDays,
    Patch<short> ApprovalLevels);

/// <summary>Every field resolved. The store never sees a patch: it sees the values to write.</summary>
public sealed record SettingsUpdate(
    string LegalName,
    string? Rfc,
    string Timezone,
    string Currency,
    short OfferValidityDays,
    short RetentionMonths,
    short SlaBusinessDays,
    short ApprovalLevels);

/// <summary>
/// The tenant's operational settings. They are read on every use instead of cached at startup:
/// "takes effect on the next operation" is a property of reading the row, not of a restart.
/// </summary>
public interface ITenantSettings
{
    Task<SettingsView> ReadAsync(CancellationToken cancellationToken);

    Task<SettingsView> UpdateAsync(SettingsUpdate update, CancellationToken cancellationToken);
}

/// <summary>
/// TEN-03. Everything here is a value somebody operates with: how long an offer is valid, how long
/// a candidate is kept, how many business days the process promises and how many approval levels a
/// request walks through. The two levels are also a constraint in the table.
/// </summary>
public sealed class SettingsHandlers(ITenantSettings settings)
{
    private static readonly string[] Currencies = ["MXN", "USD", "EUR", "CAD", "COP", "CLP", "ARS", "PEN"];

    public Task<SettingsView> ReadAsync(CancellationToken cancellationToken) =>
        settings.ReadAsync(cancellationToken);

    public async Task<SettingsView> UpdateAsync(SettingsPatch patch, CancellationToken cancellationToken)
    {
        var current = await settings.ReadAsync(cancellationToken);

        var legalName = patch.LegalName.IsSet ? patch.LegalName.Value : current.LegalName;
        if (string.IsNullOrWhiteSpace(legalName))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The legal name is required.", field: "legalName");
        }

        var rfc = NormalizeRfc(patch.Rfc.IsSet ? patch.Rfc.Value : current.Rfc);

        var timezone = patch.Timezone.IsSet ? patch.Timezone.Value : current.Timezone;
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out _))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The timezone is not a known identifier.", field: "timezone");
        }

        var currency = patch.Currency.IsSet ? patch.Currency.Value.ToUpperInvariant() : current.Currency;
        if (!Currencies.Contains(currency, StringComparer.Ordinal))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The currency is one of: {string.Join(", ", Currencies)}.",
                field: "currency");
        }

        var offerDays = patch.OfferValidityDays.IsSet ? patch.OfferValidityDays.Value : current.OfferValidityDays;
        if (offerDays is < 1 or > 60)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The offer validity is 1 to 60 days.", field: "offerValidityDays");
        }

        var retention = patch.RetentionMonths.IsSet ? patch.RetentionMonths.Value : current.RetentionMonths;
        if (retention is < 1 or > 120)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The retention is 1 to 120 months.", field: "retentionMonths");
        }

        var sla = patch.SlaBusinessDays.IsSet ? patch.SlaBusinessDays.Value : current.SlaBusinessDays;
        if (sla is < 1 or > 30)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The SLA is 1 to 30 business days.", field: "slaBusinessDays");
        }

        var levels = patch.ApprovalLevels.IsSet ? patch.ApprovalLevels.Value : current.ApprovalLevels;
        if (levels is < 1 or > 2)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The approval levels are 1 or 2: the chain is defined as two levels.",
                field: "approvalLevels");
        }

        return await settings.UpdateAsync(
            new SettingsUpdate(
                legalName.Trim(),
                rfc,
                timezone,
                currency,
                offerDays,
                retention,
                sla,
                levels),
            cancellationToken);
    }

    private static string? NormalizeRfc(string? rfc)
    {
        if (string.IsNullOrWhiteSpace(rfc))
        {
            return null;
        }

        var normalized = rfc.Trim().ToUpperInvariant();

        if (normalized.Length is < 12 or > 13 || !normalized.All(char.IsAsciiLetterOrDigit))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The RFC has 12 or 13 letters and digits.", field: "rfc");
        }

        return normalized;
    }
}
