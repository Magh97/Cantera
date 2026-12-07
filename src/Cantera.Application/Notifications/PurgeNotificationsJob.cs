namespace Cantera.Application.Notifications;

/// <summary>
/// V2-088. The retention pass: read notices and delivered mails older than the configured window
/// leave the tables; a pending mail is never dropped because it still owes a send.
/// </summary>
public interface IPurgeNotificationsJob
{
    Task<int> RunAsync(CancellationToken cancellationToken);
}
