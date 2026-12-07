namespace Cantera.Application.Requests;

/// <summary>
/// V2-048. The worker pass that sends the scheduled requests whose instant arrived. It returns how
/// many left, so the run leaves a line in the log.
/// </summary>
public interface ISendScheduledRequestsJob
{
    Task<int> RunAsync(CancellationToken cancellationToken);
}
