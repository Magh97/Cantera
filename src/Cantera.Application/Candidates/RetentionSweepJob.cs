namespace Cantera.Application.Candidates;

/// <summary>
/// CAN-06. The scheduled sweep: every candidate whose last interaction is older than the tenant's
/// retention is anonymized through the same erasure path, one at a time, and the job answers how many
/// it processed. The next pass finds them stamped and does nothing.
/// </summary>
public interface IRetentionSweepJob
{
    Task<int> RunAsync(CancellationToken cancellationToken);
}
