using Cantera.Api.Security;
using Cantera.Application.Notifications;
using Cantera.Application.Primitives;
using Cantera.Application.Tenancy;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// TEN-03. Any signed-in account may read the settings — the offer validity and the SLA are part
/// of how the work is done — and only the administrator changes them.
/// </summary>
public static class SettingsEndpoints
{
    private sealed record SettingsRequest(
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

    public static IEndpointRouteBuilder MapSettingsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/settings").WithTags("Tenant");

        group.MapGet("/", async (SettingsHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.ReadAsync(cancellationToken)))
            .WithName("settings.read")
            .WithSummary("Tenant settings")
            .RequireSignedIn();

        group.MapPatch("/", async (SettingsRequest request, SettingsHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.UpdateAsync(
                    new SettingsPatch(
                        request.LegalName,
                        request.Rfc,
                        request.Timezone,
                        request.Currency,
                        request.OfferValidityDays,
                        request.RetentionMonths,
                        request.SlaBusinessDays,
                        request.ApprovalLevels,
                        request.SmtpHost,
                        request.SmtpPort,
                        request.SmtpUser,
                        request.SmtpSender,
                        request.SmtpReplyTo,
                        request.SmtpSecret,
                        request.LogoKey,
                        request.OidcIssuer,
                        request.OidcClientId,
                        request.OidcSecret),
                    cancellationToken)))
            .WithName("settings.update")
            .WithSummary("Update settings")
            .RequireRoles(RoleKeys.Administrator);

        group.MapPost("/smtp/test", async (
                SmtpTestHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(cancellationToken)))
            .WithName("settings.smtpTest")
            .WithSummary("Send a test email with the stored SMTP settings")
            .RequireRoles(RoleKeys.Administrator);

        return endpoints;
    }
}
