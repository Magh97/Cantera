using Cantera.Application.Abstractions;
using Cantera.Application.Health;
using Cantera.Domain.Common;
using Cantera.Domain.Health;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Health;

/// <summary>
/// V2-035. The access log is written by every RH or Administration read of a health record and read
/// back with the candidate and actor names. No use case updates or deletes a row.
/// </summary>
public sealed class EfHealthAccessLogDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IClock clock) : IHealthAccessLogDirectory
{
    private const int PurposeLimit = 200;
    private const string DefaultPurpose = "Consulta del expediente de salud";

    public async Task RecordAsync(
        Guid candidateId,
        Guid? actorId,
        string? purpose,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var exists = await db.Candidates.AsNoTracking()
            .AnyAsync(candidate => candidate.Id == candidateId, cancellationToken);

        if (!exists)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var text = (purpose ?? string.Empty).Trim();

        if (text.Length > PurposeLimit)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The purpose is at most {PurposeLimit} characters.",
                field: "purpose");
        }

        db.HealthAccessLogs.Add(new HealthAccessLog
        {
            TenantId = TenantId(),
            CandidateId = candidateId,
            ActorId = actorId,
            Purpose = text.Length == 0 ? DefaultPurpose : text,
            OccurredAt = clock.UtcNow,
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<HealthAccessLogView>> ListAsync(
        Guid? candidateId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var query = db.HealthAccessLogs.AsNoTracking();

        if (candidateId is { } candidate)
        {
            query = query.Where(row => row.CandidateId == candidate);
        }

        var rows = await query
            .OrderByDescending(row => row.OccurredAt)
            .Take(200)
            .ToListAsync(cancellationToken);

        var candidateIds = rows.Select(row => row.CandidateId).Distinct().ToList();
        var userIds = rows
            .Where(row => row.ActorId is not null)
            .Select(row => row.ActorId!.Value)
            .Distinct()
            .ToList();

        var candidates = await db.Candidates.AsNoTracking()
            .Where(candidate => candidateIds.Contains(candidate.Id))
            .ToDictionaryAsync(candidate => candidate.Id, candidate => candidate.FullName, cancellationToken);

        var users = await db.UserAccounts.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return rows
            .Select(row => new HealthAccessLogView(
                row.Id,
                row.CandidateId,
                candidates.GetValueOrDefault(row.CandidateId, string.Empty),
                row.ActorId,
                row.ActorId is { } actor ? users.GetValueOrDefault(actor) : null,
                row.Purpose,
                row.OccurredAt))
            .ToList();
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A health access record is written inside a tenant; none is bound.");
}
