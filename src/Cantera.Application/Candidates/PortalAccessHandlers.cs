using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;

namespace Cantera.Application.Candidates;

/// <summary>V2-021. The link RH shares and whether the mail left.</summary>
public sealed record PortalAccessView(
    Guid CandidateId,
    Guid AccessId,
    string Link,
    DateTimeOffset ExpiresAt,
    bool EmailSent,
    string Recipient);

/// <summary>V2-021. Where the public portal lives, without the application reading configuration.</summary>
public interface IPortalAccessLink
{
    string ForAccess(Guid accessId);
}

/// <summary>
/// V2-021. Issues the portal link and sends it. Without SMTP the link still comes back to RH, who
/// can share it; the mail names the person and the window, never the CURP. A link that already
/// expired is reissued instead of sent again, and an explicit reissue invalidates the previous one.
/// </summary>
public sealed class SendPortalAccessHandler(
    ICandidatePortalIdentityDirectory identities,
    ICandidateDirectory candidates,
    IPortalAccessLink links,
    ITenantSettings settings,
    ISmtpMailer mailer,
    IClock clock)
{
    public async Task<PortalAccessView> HandleAsync(
        Guid candidateId, bool reissue, CancellationToken cancellationToken)
    {
        var candidate = await candidates.GetAsync(candidateId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.", field: "candidateId");

        if (candidate.Blocked)
        {
            throw new DomainException(ErrorCodes.CandidateBlocked, "The candidate is blocked from contact.");
        }

        var current = reissue ? null : await identities.GetAsync(candidateId, cancellationToken);

        var identity = current is null || current.ExpiresAt <= clock.UtcNow
            ? await identities.ReissueAsync(candidateId, cancellationToken)
            : current;

        var link = links.ForAccess(identity.AccessId);
        var smtp = await settings.ReadSmtpAsync(cancellationToken);
        var sent = false;

        if (smtp is not null)
        {
            try
            {
                await mailer.SendAsync(
                    smtp,
                    candidate.Email,
                    "Acceso al portal de Cantera",
                    Body(candidate.FullName, link, identity.ExpiresAt),
                    cancellationToken);
                sent = true;
            }
            catch (Exception)
            {
                // The link is already issued; RH still reads it in the answer and can share it.
            }
        }

        await identities.RecordSendAsync(candidateId, sent, identity.ExpiresAt, cancellationToken);

        return new PortalAccessView(
            candidateId,
            identity.AccessId,
            link,
            identity.ExpiresAt,
            sent,
            candidate.Email);
    }

    private static string Body(string fullName, string link, DateTimeOffset expiresAt) =>
        $"Hola {fullName}:\n\n" +
        "Tu acceso al portal de Cantera está listo. Abre el enlace e ingresa tu CURP para confirmar tu identidad.\n\n" +
        $"{link}\n\n" +
        $"El enlace vence el {expiresAt:yyyy-MM-dd HH:mm} UTC. Si no lo solicitaste, ignora este mensaje.";
}
