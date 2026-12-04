using Cantera.Application.Intakes;
using Cantera.Application.Storage;
using Cantera.Domain.Common;

namespace Cantera.Application.Mailboxes;

/// <summary>What one poll did: receipts written, messages skipped and attachments refused.</summary>
public sealed record MailboxSyncResult(int Processed, int Skipped, int Rejected);

/// <summary>
/// T-054, CVS-01 and CVS-08. Walks the configured mailbox and turns each message that carries an
/// acceptable CV into exactly one receipt. A message identifier already recorded is skipped, so
/// running the poll twice changes nothing; a message without an attachment writes no row; and an
/// attachment the rules refuse stores no bytes and is counted instead of silently disappearing.
///
/// One message becomes one receipt: a signature logo before the CV is skipped until a file the rules
/// accept appears, and a second good attachment in the same message is not a second candidacy.
/// </summary>
public sealed class SyncMailboxHandler(
    IMailbox mailbox,
    IMailboxAccountProvider accounts,
    IIntakeDirectory intakes,
    IStorage storage)
{
    public async Task<MailboxSyncResult> HandleAsync(CancellationToken cancellationToken)
    {
        var account = await accounts.ReadAsync(cancellationToken);
        var messages = await mailbox.FetchAsync(account, cancellationToken);

        var processed = 0;
        var skipped = 0;
        var rejected = 0;

        foreach (var message in messages)
        {
            if (await intakes.HasMessageAsync(message.MessageId, cancellationToken))
            {
                skipped++;
                continue;
            }

            var stored = false;
            var refused = false;

            foreach (var attachment in message.Attachments)
            {
                StoredBlob blob;
                try
                {
                    blob = await storage.PutAsync(
                        new MemoryStream(attachment.Content),
                        attachment.FileName,
                        attachment.Mime,
                        cancellationToken);
                }
                catch (DomainException refusal) when (refusal.Code == ErrorCodes.FileRejected)
                {
                    refused = true;
                    continue;
                }

                await intakes.RecordAsync(
                    blob,
                    message.FromAddress,
                    message.Subject,
                    message.ReceivedAt,
                    uploadedBy: null,
                    message.MessageId,
                    cancellationToken);

                processed++;
                stored = true;
                break;
            }

            if (!stored)
            {
                if (refused)
                {
                    rejected++;
                }
                else
                {
                    // A message with no attachments is not a CV; the mailbox is not modified, so
                    // it will be seen again next poll and skipped again, which is the honest result.
                    skipped++;
                }
            }
        }

        return new MailboxSyncResult(processed, skipped, rejected);
    }
}
