using Cantera.Application.Mailboxes;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using MimeKit;

namespace Cantera.Infrastructure.Mail;

/// <summary>
/// CVS-01. The real mailbox: IMAP over TLS, the inbox opened read-only, messages read and never
/// flagged, moved or deleted. The adapter derives a stable identifier for messages that arrive
/// without a Message-ID header, using the folder's UID validity, so a second poll recognises them.
/// </summary>
public sealed class ImapMailbox : IMailbox
{
    public async Task<IReadOnlyList<IncomingMessage>> FetchAsync(
        MailboxAccount account,
        CancellationToken cancellationToken)
    {
        using var client = new ImapClient();

        await client.ConnectAsync(
            account.Host,
            account.Port,
            account.UseSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTlsWhenAvailable,
            cancellationToken);

        await client.AuthenticateAsync(account.User, account.Password, cancellationToken);

        var inbox = client.Inbox;
        await inbox.OpenAsync(FolderAccess.ReadOnly, cancellationToken);

        var messages = new List<IncomingMessage>();

        try
        {
            var summaries = await inbox.FetchAsync(
                0, -1, MessageSummaryItems.UniqueId, cancellationToken);

            foreach (var summary in summaries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var message = await inbox.GetMessageAsync(summary.UniqueId, cancellationToken);

                messages.Add(new IncomingMessage(
                    MessageId(message, inbox, summary.UniqueId),
                    message.From.Mailboxes.FirstOrDefault()?.Address ?? "desconocido@invalid",
                    message.Subject,
                    message.Date == default ? DateTimeOffset.UtcNow : message.Date,
                    await AttachmentsAsync(message, cancellationToken)));
            }
        }
        finally
        {
            await client.DisconnectAsync(quit: true, cancellationToken);
        }

        return messages;
    }

    private static string MessageId(MimeMessage message, IMailFolder inbox, UniqueId uniqueId) =>
        string.IsNullOrWhiteSpace(message.MessageId)
            ? $"imap:{inbox.UidValidity}.{uniqueId}"
            : message.MessageId;

    private static async Task<IReadOnlyList<MailAttachment>> AttachmentsAsync(
        MimeMessage message,
        CancellationToken cancellationToken)
    {
        var attachments = new List<MailAttachment>();

        foreach (var entity in message.Attachments)
        {
            if (entity is not MimePart part || part.Content is null)
            {
                continue;
            }

            await using var buffer = new MemoryStream();
            await part.Content.DecodeToAsync(buffer, cancellationToken);

            attachments.Add(new MailAttachment(
                part.FileName ?? "adjunto",
                part.ContentType.MimeType,
                buffer.ToArray()));
        }

        return attachments;
    }
}
