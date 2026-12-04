using Cantera.Application.Mailboxes;
using Cantera.Domain.Common;
using Microsoft.Extensions.Configuration;

namespace Cantera.Infrastructure.Mail;

/// <summary>
/// CVS-01. The single-tenant install's mailbox, read from configuration at the moment of the poll
/// so a corrected credential takes effect on the next run without a restart. The per-tenant
/// encrypted columns in <c>tenant_setting</c> are for the hosted settings screen; this adapter is
/// the on-premise path and is deliberately the only place that reads a password.
/// </summary>
public sealed class ConfiguredMailboxAccount(IConfiguration configuration) : IMailboxAccountProvider
{
    public Task<MailboxAccount> ReadAsync(CancellationToken cancellationToken)
    {
        var host = configuration["Mailbox:Host"];
        var user = configuration["Mailbox:User"];
        var password = configuration["Mailbox:Password"];

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(password))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The mailbox is not configured. Set Mailbox:Host, Mailbox:User and Mailbox:Password.",
                field: "mailbox");
        }

        var port = int.TryParse(configuration["Mailbox:Port"], out var parsedPort) ? parsedPort : 993;
        var useSsl = !bool.TryParse(configuration["Mailbox:UseSsl"], out var parsedSsl) || parsedSsl;

        return Task.FromResult(new MailboxAccount(host, port, user, password, useSsl));
    }
}
