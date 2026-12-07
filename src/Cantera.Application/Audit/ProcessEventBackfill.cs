namespace Cantera.Application.Audit;

/// <summary>
/// V2-097. Reconstructs the process events the old rows never wrote. It reads stage transitions,
/// contracts and finalists, skips the events that already exist and never duplicates a row, so the
/// command can run twice.
/// </summary>
public interface IProcessEventBackfill
{
    Task<int> RunAsync(CancellationToken cancellationToken);
}
