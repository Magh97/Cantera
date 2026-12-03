namespace Cantera.Application.Abstractions;

/// <summary>
/// One message to queue. The recipient is an address and not an account, because "dirección" is
/// several people and a role is not somebody who can read a mailbox.
/// </summary>
public sealed record RequestNotification(string TemplateKey, string Recipient, Guid SubjectRef);

/// <summary>
/// NFR-3.4. A notification is queued, not sent: the row is written inside the transaction that
/// caused it, and the worker sends it afterwards. A mail server that is down must not roll back an
/// approval, and an approval that rolled back must not leave a mail saying it happened.
/// </summary>
public interface INotifier
{
    Task QueueAsync(IReadOnlyList<RequestNotification> notifications, CancellationToken cancellationToken);
}
