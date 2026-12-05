using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// T-114 and CAN-06. The candidate's own last activity decides, not the application's: a person who
/// wrote once and never moved is still a person the retention promises to forget.
/// </summary>
public sealed class EfRetentionSweepJob(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    ICandidateEraser eraser,
    IClock clock) : IRetentionSweepJob
{
    private const short DefaultRetentionMonths = 24;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A retention sweep runs inside a tenant; none is bound.");

        List<Guid> due;

        await using (var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken))
        {
            var settings = await db.TenantSettings.AsNoTracking()
                .SingleOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken);

            var retention = settings?.RetentionMonths ?? DefaultRetentionMonths;
            var cutoff = clock.UtcNow.AddMonths(-retention);

            due = await db.Candidates.AsNoTracking()
                .Where(candidate => candidate.AnonymizedAt == null && candidate.LastActivityAt < cutoff)
                .Select(candidate => candidate.Id)
                .ToListAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        foreach (var id in due)
        {
            await eraser.EraseAsync(id, cancellationToken);
        }

        return due.Count;
    }
}
