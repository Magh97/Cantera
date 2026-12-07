using Cantera.Application.Abstractions;
using Cantera.Application.Offers;
using Cantera.Application.Org.Calendar;
using Cantera.Application.Reports;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Reports;

/// <summary>
/// V2-093. The time metrics of one range: response from the application to its first move, the age
/// of the active applications, the duration of each stage and the time to fill. Every count uses
/// the organization calendar through <see cref="IWorkingDays"/>.
/// </summary>
public sealed class EfTimeMetricsDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IClock clock,
    IWorkingDays workingDays) : ITimeMetricsDirectory
{
    public async Task<TimeMetricsReport> ReadAsync(
        ReportRange range, Guid? organizationId, Guid? recruiterId, CancellationToken cancellationToken)
    {
        var start = new DateTimeOffset(range.From.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var end = new DateTimeOffset(range.To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var stages = await db.PipelineStages.AsNoTracking()
            .Where(stage => stage.Kind == StageKind.Active)
            .OrderBy(stage => stage.Position)
            .ToListAsync(cancellationToken);

        var createdQuery =
            from application in db.Applications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            join unit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals unit.Id
            where candidate.CreatedAt >= start && candidate.CreatedAt < end
            select new { application.Id, candidate.CreatedAt, unit.OrganizationId };

        if (organizationId is { } organization)
        {
            createdQuery = createdQuery.Where(row => row.OrganizationId == organization);
        }

        var created = await createdQuery.ToListAsync(cancellationToken);
        var createdIds = created.Select(row => row.Id).ToList();

        var firstMoves = await db.StageTransitions.AsNoTracking()
            .Where(row => createdIds.Contains(row.ApplicationId))
            .GroupBy(row => row.ApplicationId)
            .Select(group => new { ApplicationId = group.Key, At = group.Min(row => row.OccurredAt) })
            .ToDictionaryAsync(row => row.ApplicationId, row => row.At, cancellationToken);

        // V2-100. The first response is the earliest of the first stage move and the screening
        // decision, because a recruiter may answer with the filter before moving the card.
        var firstScreens = await db.ScreeningDecisions.AsNoTracking()
            .Where(row => createdIds.Contains(row.ApplicationId))
            .GroupBy(row => row.ApplicationId)
            .Select(group => new { ApplicationId = group.Key, At = group.Min(row => row.DecidedAt) })
            .ToDictionaryAsync(row => row.ApplicationId, row => row.At, cancellationToken);

        var responseDays = new List<int>();

        var exitsQuery =
            from transition in db.StageTransitions.AsNoTracking()
            join application in db.Applications.AsNoTracking() on transition.ApplicationId equals application.Id
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            join unit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals unit.Id
            where transition.OccurredAt >= start && transition.OccurredAt < end && transition.FromStageId != null
            select new
            {
                transition.ApplicationId,
                transition.FromStageId,
                transition.OccurredAt,
                unit.OrganizationId,
            };

        if (organizationId is { } only)
        {
            exitsQuery = exitsQuery.Where(row => row.OrganizationId == only);
        }

        var exits = await exitsQuery.ToListAsync(cancellationToken);
        var exitIds = exits.Select(row => row.ApplicationId).Distinct().ToList();

        var history = await db.StageTransitions.AsNoTracking()
            .Where(row => exitIds.Contains(row.ApplicationId))
            .Select(row => new { row.ApplicationId, row.ToStageId, row.OccurredAt })
            .ToListAsync(cancellationToken);

        var entryCreated = await (
            from application in db.Applications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            where exitIds.Contains(application.Id)
            select new { application.Id, candidate.CreatedAt })
            .ToDictionaryAsync(row => row.Id, row => row.CreatedAt, cancellationToken);

        var stageRows = new List<StageTimeRow>();
        var exitStats = new List<(Guid ApplicationId, int Days, int Sla)>();
        var activeStats = new List<(Guid ApplicationId, int Days, int Sla)>();

        foreach (var stage in stages)
        {
            var durations = new List<int>();

            foreach (var exit in exits.Where(row => row.FromStageId == stage.Id))
            {
                var entryAt = history
                    .Where(row => row.ApplicationId == exit.ApplicationId
                        && row.ToStageId == stage.Id
                        && row.OccurredAt < exit.OccurredAt)
                    .OrderByDescending(row => row.OccurredAt)
                    .Select(row => (DateTimeOffset?)row.OccurredAt)
                    .FirstOrDefault()
                    ?? entryCreated.GetValueOrDefault(exit.ApplicationId, exit.OccurredAt);

                var days = await workingDays.BetweenAsync(
                    DateOnly.FromDateTime(entryAt.UtcDateTime),
                    DateOnly.FromDateTime(exit.OccurredAt.UtcDateTime),
                    exit.OrganizationId,
                    cancellationToken);

                durations.Add(days);
                exitStats.Add((exit.ApplicationId, days, stage.SlaDays));
            }

            var within = durations.Count(days => days <= stage.SlaDays);

            stageRows.Add(new StageTimeRow(
                stage.Key,
                stage.Name,
                durations.Count,
                durations.Count == 0 ? 0 : durations.Average(),
                Median(durations),
                within,
                0,
                stage.SlaDays));
        }

        var activeQuery =
            from application in db.Applications.AsNoTracking()
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            join unit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals unit.Id
            where application.Status == ApplicationStatus.Active
            select new { application.Id, application.CurrentStageId, application.CurrentSince, unit.OrganizationId };

        if (organizationId is { } scope)
        {
            activeQuery = activeQuery.Where(row => row.OrganizationId == scope);
        }

        var active = await activeQuery.ToListAsync(cancellationToken);
        var agingRows = new List<StageTimeRow>();

        foreach (var stage in stages)
        {
            var ages = new List<int>();

            foreach (var application in active.Where(row => row.CurrentStageId == stage.Id))
            {
                var age = await workingDays.BetweenAsync(
                    DateOnly.FromDateTime(application.CurrentSince.UtcDateTime),
                    today,
                    application.OrganizationId,
                    cancellationToken);

                ages.Add(age);
                activeStats.Add((application.Id, age, stage.SlaDays));
            }

            var overdue = ages.Count(days => days > stage.SlaDays);

            agingRows.Add(new StageTimeRow(
                stage.Key,
                stage.Name,
                ages.Count,
                ages.Count == 0 ? 0 : ages.Average(),
                Median(ages),
                ages.Count - overdue,
                overdue,
                stage.SlaDays));
        }

        var contractsQuery =
            from contract in db.Contracts.AsNoTracking()
            join application in db.Applications.AsNoTracking() on contract.ApplicationId equals application.Id
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            join unit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals unit.Id
            join request in db.HeadcountRequests.AsNoTracking() on vacancy.RequestId equals request.Id
            where contract.RegisteredAt >= start && contract.RegisteredAt < end
            select new
            {
                application.Id,
                contract.RegisteredAt,
                request.SentAt,
                request.CreatedAt,
                unit.OrganizationId,
            };

        if (organizationId is { } filter)
        {
            contractsQuery = contractsQuery.Where(row => row.OrganizationId == filter);
        }

        var contracts = await contractsQuery.ToListAsync(cancellationToken);

        var applicationIds = created.Select(row => row.Id)
            .Concat(exits.Select(row => row.ApplicationId))
            .Concat(active.Select(row => row.Id))
            .Concat(contracts.Select(row => row.Id))
            .Distinct()
            .ToList();

        var applicationRequests = await (
            from application in db.Applications.AsNoTracking()
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            where applicationIds.Contains(application.Id)
            select new { application.Id, vacancy.RequestId })
            .ToDictionaryAsync(row => row.Id, row => row.RequestId, cancellationToken);

        var requestIds = applicationRequests.Values.Distinct().ToList();

        var assignments = await db.RequestAssignments.AsNoTracking()
            .Where(row => row.Active && requestIds.Contains(row.RequestId))
            .OrderByDescending(row => row.AssignedAt)
            .ToListAsync(cancellationToken);

        var requestRecruiter = assignments
            .GroupBy(row => row.RequestId)
            .ToDictionary(group => group.Key, group => (Guid?)group.First().RecruiterUserId);

        var applicationRecruiter = applicationRequests
            .Where(row => requestRecruiter.ContainsKey(row.Value))
            .ToDictionary(row => row.Key, row => requestRecruiter[row.Value]!.Value);

        var recruiterIds = applicationRecruiter.Values.Distinct().ToList();

        var recruiterNames = await db.UserAccounts.AsNoTracking()
            .Where(user => recruiterIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName, cancellationToken);

        if (recruiterId is { } wanted)
        {
            created = created.Where(row => applicationRecruiter.GetValueOrDefault(row.Id) == wanted).ToList();
            exits = exits.Where(row => applicationRecruiter.GetValueOrDefault(row.ApplicationId) == wanted).ToList();
            active = active.Where(row => applicationRecruiter.GetValueOrDefault(row.Id) == wanted).ToList();
            contracts = contracts.Where(row => applicationRecruiter.GetValueOrDefault(row.Id) == wanted).ToList();
        }

        foreach (var row in created)
        {
            var answers = new List<DateTimeOffset>();

            if (firstMoves.TryGetValue(row.Id, out var movedAt))
            {
                answers.Add(movedAt);
            }

            if (firstScreens.TryGetValue(row.Id, out var screenedAt))
            {
                answers.Add(screenedAt);
            }

            if (answers.Count == 0)
            {
                continue;
            }

            var at = answers.Min();

            responseDays.Add(await workingDays.BetweenAsync(
                DateOnly.FromDateTime(row.CreatedAt.UtcDateTime),
                DateOnly.FromDateTime(at.UtcDateTime),
                row.OrganizationId,
                cancellationToken));
        }

        var fillDays = new List<int>();

        foreach (var contract in contracts)
        {
            var sent = contract.SentAt ?? contract.CreatedAt;
            fillDays.Add(await workingDays.BetweenAsync(
                DateOnly.FromDateTime(sent.UtcDateTime),
                DateOnly.FromDateTime(contract.RegisteredAt.UtcDateTime),
                contract.OrganizationId,
                cancellationToken));
        }

        var recruiterRows = recruiterIds
            .Select(id =>
            {
                var own = exitStats
                    .Where(row => applicationRecruiter.GetValueOrDefault(row.ApplicationId) == id)
                    .ToList();

                var overdue = activeStats.Count(row =>
                    row.Days > row.Sla
                    && applicationRecruiter.GetValueOrDefault(row.ApplicationId) == id);

                return new RecruiterSlaRow(
                    id,
                    recruiterNames.GetValueOrDefault(id, id.ToString()),
                    own.Count,
                    own.Count(row => row.Days <= row.Sla),
                    overdue);
            })
            .OrderByDescending(row => row.Exits)
            .ThenBy(row => row.RecruiterName)
            .ToList();

        await transaction.CommitAsync(cancellationToken);

        return new TimeMetricsReport(
            start,
            end.AddDays(-1),
            new ResponseTimeMetric(responseDays.Count, responseDays.Count == 0 ? 0 : responseDays.Average(), Median(responseDays)),
            agingRows,
            stageRows,
            new TimeToFillMetric(fillDays.Count, fillDays.Count == 0 ? 0 : fillDays.Average()),
            recruiterRows);
    }

    private static int Median(List<int> values)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        var sorted = values.OrderBy(value => value).ToList();
        var middle = sorted.Count / 2;

        return sorted.Count % 2 == 1
            ? sorted[middle]
            : (int)Math.Round((sorted[middle - 1] + sorted[middle]) / 2.0, MidpointRounding.AwayFromZero);
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("The time metrics live inside a tenant; none is bound.");
}
