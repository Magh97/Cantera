using Cantera.Application.Abstractions;
using Cantera.Application.Iam.Users;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;

namespace Cantera.Application.Notifications;

/// <summary>NOT-03. What a test send reports: success, or the SMTP code that refused it.</summary>
public sealed record SmtpTestResult(bool Sent, string? ErrorCode, string? Detail);

/// <summary>
/// NOT-02 and NOT-03. The one door to a mail server. The test send reports the error; the worker
/// send throws so the log row can record it and retry.
/// </summary>
public interface ISmtpMailer
{
    Task<SmtpTestResult> SendTestAsync(
        SmtpConfiguration configuration, string recipient, CancellationToken cancellationToken);

    Task SendAsync(
        SmtpConfiguration configuration, string recipient, string subject, string body, CancellationToken cancellationToken);
}

/// <summary>
/// T-105 and NOT-03. The test is sent to the signed-in administrator, the account that just proved
/// it can sign in, so a wrong recipient cannot be mistaken for a wrong SMTP server.
/// </summary>
public sealed class SmtpTestHandler(
    ITenantSettings settings,
    ISmtpMailer mailer,
    IUserDirectory users,
    IAuditContext auditContext)
{
    public async Task<SmtpTestResult> HandleAsync(CancellationToken cancellationToken)
    {
        var configuration = await settings.ReadSmtpAsync(cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.ValidationFailed,
                "Configure the SMTP host, port and sender before testing.",
                field: "smtpHost");

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("A test send has an actor; the endpoint is not guarded.");

        var actor = await users.FindAsync(actorId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The account does not exist.");

        return await mailer.SendTestAsync(configuration, actor.Account.Email, cancellationToken);
    }
}
