using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Application.Storage;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// T-113 and CAN-05. The person is anonymised, the bytes of the CV and the hiring documents are
/// deleted, the rows and the timeline stay, and the audit records that somebody asked for it. The
/// contract file is not touched: it belongs to the company's signed record, not to the candidate.
/// </summary>
public sealed class EfCandidateEraser(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IStorage storage,
    IAuditWriter audit,
    IClock clock) : ICandidateEraser
{
    public async Task<CandidateEraseView> EraseAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An erasure runs inside a tenant; none is bound.");

        DateTimeOffset anonymizedAt;

        await using (var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken))
        {
            var candidate = await db.Candidates
                .SingleOrDefaultAsync(row => row.Id == candidateId, cancellationToken)
                ?? throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.");

            if (candidate.AnonymizedAt is null)
            {
                candidate.Anonymize(clock.UtcNow);

                var intakeFiles = await db.Intakes.AsNoTracking()
                    .Where(intake => intake.CandidateId == candidateId)
                    .Select(intake => intake.FileId)
                    .ToListAsync(cancellationToken);

                var documentFiles = await (
                    from document in db.HiringDocuments.AsNoTracking()
                    join application in db.Applications.AsNoTracking() on document.ApplicationId equals application.Id
                    where application.CandidateId == candidateId
                    select document.FileId).ToListAsync(cancellationToken);

                var fileIds = intakeFiles.Concat(documentFiles).Distinct().ToList();

                var keys = await db.StoredFiles.AsNoTracking()
                    .Where(file => fileIds.Contains(file.Id))
                    .Select(file => file.StorageKey)
                    .ToListAsync(cancellationToken);

                foreach (var key in keys)
                {
                    await storage.DeleteAsync(key, cancellationToken);
                }

                await audit.WriteAsync(
                    "candidate",
                    candidateId,
                    "erased",
                    null,
                    new { anonymized = true },
                    "CAN-05 erasure",
                    cancellationToken);

                await db.SaveChangesAsync(cancellationToken);
            }

            anonymizedAt = candidate.AnonymizedAt!.Value;
            await transaction.CommitAsync(cancellationToken);
        }

        return new CandidateEraseView(candidateId, anonymizedAt);
    }
}
