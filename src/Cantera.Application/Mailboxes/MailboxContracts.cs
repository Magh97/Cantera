namespace Cantera.Application.Mailboxes;

/// <summary>One attachment as the mailbox handed it over: a name, a declared type and its bytes.</summary>
public sealed record MailAttachment(string FileName, string Mime, byte[] Content);

/// <summary>
/// CVS-01 and CVS-08. One message with the metadata a receipt needs. The message identifier is the
/// RFC header when the sender provided one, and the adapter derives a stable one from the mailbox
/// otherwise, so the same message is recognised on the next poll.
/// </summary>
public sealed record IncomingMessage(
    string MessageId,
    string FromAddress,
    string? Subject,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<MailAttachment> Attachments);

/// <summary>The account the poller connects to. The password never leaves this record.</summary>
public sealed record MailboxAccount(string Host, int Port, string User, string Password, bool UseSsl);

/// <summary>CVS-01. The configured mailbox an operation reads before it connects.</summary>
public interface IMailboxAccountProvider
{
    Task<MailboxAccount> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>
/// CVS-01. The mailbox as the product sees it: a list of messages that arrived. The adapter opens
/// the folder read-only and never moves, flags or deletes a message — the client's inbox is theirs.
/// </summary>
public interface IMailbox
{
    Task<IReadOnlyList<IncomingMessage>> FetchAsync(MailboxAccount account, CancellationToken cancellationToken);
}
