using System.Net.Mail;
using Cantera.Application.Abstractions;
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
    short ApprovalLevels,
    string? SmtpHost,
    int? SmtpPort,
    string? SmtpUser,
    string? SmtpSender,
    string? SmtpReplyTo,
    bool SmtpHasSecret,
    string? LogoKey,
    string? OidcIssuer,
    string? OidcClientId,
    bool OidcHasSecret);

/// <summary>The three states of a field, straight from the request.</summary>
public sealed record SettingsPatch(
    Patch<string> LegalName,
    Patch<string?> Rfc,
    Patch<string> Timezone,
    Patch<string> Currency,
    Patch<short> OfferValidityDays,
    Patch<short> RetentionMonths,
    Patch<short> SlaBusinessDays,
    Patch<short> ApprovalLevels,
    Patch<string?> SmtpHost,
    Patch<int?> SmtpPort,
    Patch<string?> SmtpUser,
    Patch<string?> SmtpSender,
    Patch<string?> SmtpReplyTo,
    Patch<string?> SmtpSecret,
    Patch<string?> LogoKey,
    Patch<string?> OidcIssuer,
    Patch<string?> OidcClientId,
    Patch<string?> OidcSecret);

/// <summary>Every field resolved. The store never sees a patch: it sees the values to write.</summary>
public sealed record SettingsUpdate(
    string LegalName,
    string? Rfc,
    string Timezone,
    string Currency,
    short OfferValidityDays,
    short RetentionMonths,
    short SlaBusinessDays,
    short ApprovalLevels,
    string? SmtpHost,
    int? SmtpPort,
    string? SmtpUser,
    string? SmtpSender,
    string? SmtpReplyTo,
    byte[]? SmtpSecretEncrypted,
    bool SmtpSecretSet,
    string? LogoKey,
    string? OidcIssuer,
    string? OidcClientId,
    byte[]? OidcSecretEncrypted,
    bool OidcSecretSet);

/// <summary>NOT-03. What a sender needs, with the secret already decrypted for the adapter only.</summary>
public sealed record SmtpConfiguration(
    string Host,
    int Port,
    string? User,
    string? Secret,
    string Sender,
    string? ReplyTo,
    string? LogoKey);

/// <summary>IAM-08. The tenant's directory: issuer, client and the secret only the provider reads.</summary>
public sealed record OidcConfiguration(
    string Issuer,
    string ClientId,
    string? Secret);

/// <summary>
/// The tenant's operational settings. They are read on every use instead of cached at startup:
/// "takes effect on the next operation" is a property of reading the row, not of a restart.
/// </summary>
public interface ITenantSettings
{
    Task<SettingsView> ReadAsync(CancellationToken cancellationToken);

    Task<SettingsView> UpdateAsync(SettingsUpdate update, CancellationToken cancellationToken);

    Task<SmtpConfiguration?> ReadSmtpAsync(CancellationToken cancellationToken);

    Task<OidcConfiguration?> ReadOidcAsync(CancellationToken cancellationToken);
}

/// <summary>
/// TEN-03, TEN-02 and NOT-03. Everything here is a value somebody operates with: how long an offer
/// is valid, how long a candidate is kept, how many business days the process promises, how many
/// approval levels a request walks through, and the SMTP the notifications leave from. The secret is
/// write-only: the view says whether one exists and never returns it.
/// </summary>
public sealed class SettingsHandlers(ITenantSettings settings, ISecretProtector protector)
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

        var smtpHost = patch.SmtpHost.IsSet ? Normalize(patch.SmtpHost.Value) : current.SmtpHost;
        var smtpPort = patch.SmtpPort.IsSet ? patch.SmtpPort.Value : current.SmtpPort;
        var smtpUser = patch.SmtpUser.IsSet ? Normalize(patch.SmtpUser.Value) : current.SmtpUser;
        var smtpSender = patch.SmtpSender.IsSet ? Normalize(patch.SmtpSender.Value) : current.SmtpSender;
        var smtpReplyTo = patch.SmtpReplyTo.IsSet ? Normalize(patch.SmtpReplyTo.Value) : current.SmtpReplyTo;
        var logoKey = patch.LogoKey.IsSet ? Normalize(patch.LogoKey.Value) : current.LogoKey;

        if (smtpPort is { } port && port is < 1 or > 65_535)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The SMTP port is 1 to 65535.", field: "smtpPort");
        }

        if (smtpSender is not null && !IsEmail(smtpSender))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The sender is not an email address.", field: "smtpSender");
        }

        if (smtpReplyTo is not null && !IsEmail(smtpReplyTo))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The reply-to is not an email address.", field: "smtpReplyTo");
        }

        var oidcIssuer = patch.OidcIssuer.IsSet ? Normalize(patch.OidcIssuer.Value) : current.OidcIssuer;
        var oidcClientId = patch.OidcClientId.IsSet ? Normalize(patch.OidcClientId.Value) : current.OidcClientId;

        if (oidcIssuer is not null)
        {
            if (!Uri.TryCreate(oidcIssuer, UriKind.Absolute, out var issuer)
                || (issuer.Scheme != Uri.UriSchemeHttps && !(issuer.Scheme == Uri.UriSchemeHttp && issuer.IsLoopback)))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "The issuer is an absolute https URL (http is accepted only for localhost).",
                    field: "oidcIssuer");
            }

            if (string.IsNullOrWhiteSpace(oidcClientId))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "A client id is required when the directory is configured.",
                    field: "oidcClientId");
            }
        }
        else
        {
            oidcClientId = null;
        }

        byte[]? oidcSecret = null;
        var oidcSecretSet = false;

        if (patch.OidcSecret.IsSet)
        {
            oidcSecretSet = true;
            oidcSecret = string.IsNullOrWhiteSpace(patch.OidcSecret.Value)
                ? null
                : protector.Protect(patch.OidcSecret.Value.Trim());
        }

        if (oidcIssuer is null)
        {
            // Turning the directory off clears its secret; a client id without an issuer is noise.
            oidcSecret = null;
            oidcSecretSet = true;
        }

        byte[]? secret = null;
        var secretSet = false;

        if (patch.SmtpSecret.IsSet)
        {
            secretSet = true;
            secret = string.IsNullOrWhiteSpace(patch.SmtpSecret.Value)
                ? null
                : protector.Protect(patch.SmtpSecret.Value.Trim());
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
                levels,
                smtpHost,
                smtpPort,
                smtpUser,
                smtpSender,
                smtpReplyTo,
                secret,
                secretSet,
                logoKey,
                oidcIssuer,
                oidcClientId,
                oidcSecret,
                oidcSecretSet),
            cancellationToken);
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsEmail(string value) => MailAddress.TryCreate(value, out _);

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
