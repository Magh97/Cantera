using System.Globalization;
using Cantera.Application.Abstractions;
using Cantera.Application.Offers;
using Cantera.Application.Reports;
using Cantera.Domain.Contracts;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Reports;

/// <summary>
/// T-109 and RPT-01 to RPT-04. The funnel and the sources share the cohort of candidates created in
/// the range; time to fill and cost per hire share the contracts registered in it. That split is the
/// definition of each report, written once.
/// </summary>
public sealed class EfReportDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IClock clock,
    Cantera.Application.Org.Calendar.IWorkingDays? workingDays = null) : IReportDirectory
{
    public async Task<FunnelReport> FunnelAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var stages = await db.PipelineStages.AsNoTracking()
            .Where(stage => stage.Kind == StageKind.Active)
            .OrderBy(stage => stage.Position)
            .ToListAsync(cancellationToken);

        var cohort = await CohortAsync(range, organizations, cancellationToken);
        var ids = cohort.Select(row => row.ApplicationId).ToList();

        var reached = await db.StageTransitions.AsNoTracking()
            .Where(transition => ids.Contains(transition.ApplicationId))
            .Select(transition => new { transition.ApplicationId, transition.ToStageId })
            .ToListAsync(cancellationToken);

        var reachedSet = reached
            .Select(row => (row.ApplicationId, row.ToStageId))
            .ToHashSet();

        var rows = new List<FunnelRow>(stages.Count);
        int? previous = null;

        for (var index = 0; index < stages.Count; index++)
        {
            var stage = stages[index];

            var count = index == 0
                ? cohort.Count
                : cohort.Count(row => row.StageId == stage.Id || reachedSet.Contains((row.ApplicationId, stage.Id)));

            double? conversion = previous is null or 0 ? null : (double)count / previous.Value;
            rows.Add(new FunnelRow(stage.Key, stage.Name, stage.Position, count, conversion));
            previous = count;
        }

        await transaction.CommitAsync(cancellationToken);
        return new FunnelReport(range.From, range.To, cohort.Count, rows);
    }

    public async Task<TimeToFillReport> TimeToFillAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken)
    {
        var (from, to) = Bounds(range);
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var contracts = await db.Contracts.AsNoTracking()
            .Where(contract => contract.RegisteredAt >= from && contract.RegisteredAt < to)
            .ToListAsync(cancellationToken);

        var context = await ContractContextAsync(contracts, organizations, cancellationToken);

        var unitIds = context.Vacancies.Values.Select(vacancy => vacancy.UnitId).Distinct().ToList();
        var units = await db.OrgUnits.AsNoTracking()
            .Where(unit => unitIds.Contains(unit.Id))
            .Select(unit => new { unit.Id, unit.OrganizationId })
            .ToDictionaryAsync(unit => unit.Id, unit => unit.OrganizationId, cancellationToken);

        var entries = new List<(Guid VacancyId, string Title, int Days)>();

        foreach (var contract in contracts)
        {
            if (!context.Applications.TryGetValue(contract.ApplicationId, out var application)
                || !context.Vacancies.TryGetValue(application.VacancyId, out var vacancy)
                || !context.ApprovedAt.TryGetValue(vacancy.RequestId, out var approvedAt))
            {
                continue;
            }

            var startDay = DateOnly.FromDateTime(approvedAt.UtcDateTime);
            var endDay = DateOnly.FromDateTime(contract.RegisteredAt.UtcDateTime);
            var organizationId = units.GetValueOrDefault(vacancy.UnitId);
            var days = workingDays is null
                ? BusinessDays.Between(startDay, endDay)
                : await workingDays.BetweenAsync(startDay, endDay, organizationId, cancellationToken);

            entries.Add((vacancy.Id, vacancy.TemplateSnapshot.PositionTitle, days));
        }

        var rows = entries
            .GroupBy(entry => entry.VacancyId)
            .Select(group => new TimeToFillRow(
                group.Key,
                group.First().Title,
                group.Count(),
                group.Average(entry => entry.Days)))
            .ToList();

        var hires = entries.Count;
        var average = hires == 0 ? 0 : entries.Average(entry => entry.Days);

        await transaction.CommitAsync(cancellationToken);
        return new TimeToFillReport(range.From, range.To, hires, average, rows);
    }

    public async Task<CostPerHireReport> CostPerHireAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken)
    {
        var (from, to) = Bounds(range);
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var contracts = await db.Contracts.AsNoTracking()
            .Where(contract => contract.RegisteredAt >= from && contract.RegisteredAt < to)
            .ToListAsync(cancellationToken);

        var context = await ContractContextAsync(contracts, organizations, cancellationToken);
        var vacancyIds = context.Applications.Values
            .Where(application => context.Vacancies.ContainsKey(application.VacancyId))
            .Select(application => application.VacancyId)
            .Distinct()
            .ToList();

        var channelIds = await db.VacancyChannels.AsNoTracking()
            .Where(channel => vacancyIds.Contains(channel.VacancyId))
            .Select(channel => channel.Id)
            .ToListAsync(cancellationToken);

        var costs = await db.PublicationRecords.AsNoTracking()
            .Where(record => channelIds.Contains(record.VacancyChannelId))
            .GroupBy(record => record.VacancyChannelId)
            .Select(group => new { ChannelId = group.Key, Cost = group.Sum(record => record.Cost) })
            .ToListAsync(cancellationToken);

        var vacancyChannels = await db.VacancyChannels.AsNoTracking()
            .Where(channel => vacancyIds.Contains(channel.VacancyId))
            .Select(channel => new { channel.Id, channel.VacancyId })
            .ToListAsync(cancellationToken);

        var costByVacancy = vacancyChannels
            .GroupBy(channel => channel.VacancyId)
            .ToDictionary(
                group => group.Key,
                group => costs.Where(cost => group.Any(channel => channel.Id == cost.ChannelId))
                    .Sum(cost => cost.Cost));

        var hiresByVacancy = contracts
            .Select(contract => context.Applications.TryGetValue(contract.ApplicationId, out var application) ? application.VacancyId : Guid.Empty)
            .Where(vacancyId => vacancyId != Guid.Empty)
            .GroupBy(vacancyId => vacancyId)
            .ToDictionary(group => group.Key, group => group.Count());

        var rows = hiresByVacancy
            .Select(pair =>
            {
                var vacancy = context.Vacancies[pair.Key];
                var cost = costByVacancy.GetValueOrDefault(pair.Key);
                var perHire = pair.Value == 0 ? 0 : cost / pair.Value;

                return new CostPerHireRow(
                    pair.Key, vacancy.TemplateSnapshot.PositionTitle, pair.Value, cost, perHire);
            })
            .OrderByDescending(row => row.Hires)
            .ToList();

        var totalHires = rows.Sum(row => row.Hires);
        var totalCost = rows.Sum(row => row.Cost);
        var costPerHire = totalHires == 0 ? 0 : totalCost / totalHires;

        await transaction.CommitAsync(cancellationToken);
        return new CostPerHireReport(range.From, range.To, totalHires, totalCost, costPerHire, rows);
    }

    public async Task<SourceReport> SourcesAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var cohort = await CohortAsync(range, organizations, cancellationToken);
        var ids = cohort.Select(row => row.ApplicationId).ToList();

        var interviewed = (await db.Interviews.AsNoTracking()
            .Where(interview => ids.Contains(interview.ApplicationId))
            .Select(interview => interview.ApplicationId)
            .Distinct()
            .ToListAsync(cancellationToken))
            .ToHashSet();

        var hired = (await db.Contracts.AsNoTracking()
            .Where(contract => ids.Contains(contract.ApplicationId))
            .Select(contract => contract.ApplicationId)
            .Distinct()
            .ToListAsync(cancellationToken))
            .ToHashSet();

        var channels = await db.PublicationChannels.AsNoTracking()
            .ToDictionaryAsync(channel => channel.Id, channel => channel.Name, cancellationToken);

        var rows = cohort
            .GroupBy(row => row.SourceChannelId)
            .Select(group =>
            {
                var applications = group.Count();
                var interviews = group.Count(row => interviewed.Contains(row.ApplicationId));
                var hires = group.Count(row => hired.Contains(row.ApplicationId));
                var rate = applications == 0 ? 0 : (double)hires / applications;

                return new SourceRow(
                    group.Key,
                    channels.GetValueOrDefault(group.Key, "Canal desconocido"),
                    applications,
                    interviews,
                    hires,
                    rate);
            })
            .OrderByDescending(row => row.Applications)
            .ToList();

        await transaction.CommitAsync(cancellationToken);
        return new SourceReport(range.From, range.To, cohort.Count, rows);
    }

    public async Task<SlaReport> SlaAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken)
    {
        var (start, end) = Bounds(range);
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var stages = await db.PipelineStages.AsNoTracking()
            .Where(stage => stage.Kind == StageKind.Active)
            .OrderBy(stage => stage.Position)
            .ToListAsync(cancellationToken);

        var exitsQuery =
            from transition in db.StageTransitions.AsNoTracking()
            join application in db.Applications.AsNoTracking() on transition.ApplicationId equals application.Id
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            join unit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals unit.Id
            where transition.OccurredAt >= start
                && transition.OccurredAt < end
                && transition.FromStageId != null
            select new
            {
                transition.ApplicationId,
                transition.FromStageId,
                transition.OccurredAt,
                unit.OrganizationId,
            };

        if (organizations is not null)
        {
            exitsQuery = exitsQuery.Where(row =>
                row.OrganizationId != null && organizations.Contains(row.OrganizationId.Value));
        }

        var exits = await exitsQuery.ToListAsync(cancellationToken);

        var applicationIds = exits.Select(exit => exit.ApplicationId).Distinct().ToList();

        var history = await db.StageTransitions.AsNoTracking()
            .Where(transition => applicationIds.Contains(transition.ApplicationId))
            .Select(transition => new { transition.ApplicationId, transition.ToStageId, transition.OccurredAt })
            .ToListAsync(cancellationToken);

        var createdQuery =
            from application in db.Applications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            join unit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals unit.Id
            where applicationIds.Contains(application.Id)
            select new { application.Id, candidate.CreatedAt, unit.OrganizationId };

        if (organizations is not null)
        {
            createdQuery = createdQuery.Where(row =>
                row.OrganizationId != null && organizations.Contains(row.OrganizationId.Value));
        }

        var created = await createdQuery
            .Select(row => new { row.Id, row.CreatedAt })
            .ToDictionaryAsync(row => row.Id, row => row.CreatedAt, cancellationToken);

        var activeQuery =
            from application in db.Applications.AsNoTracking()
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            join unit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals unit.Id
            where application.Status == ApplicationStatus.Active
            select new { application.CurrentStageId, application.CurrentSince, unit.OrganizationId };

        if (organizations is not null)
        {
            activeQuery = activeQuery.Where(row =>
                row.OrganizationId != null && organizations.Contains(row.OrganizationId.Value));
        }

        var active = await activeQuery
            .Select(row => new { row.CurrentStageId, row.CurrentSince, row.OrganizationId })
            .ToListAsync(cancellationToken);

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var rows = new List<SlaRow>(stages.Count);

        foreach (var stage in stages)
        {
            var durations = new List<int>();

            foreach (var exit in exits.Where(exit => exit.FromStageId == stage.Id))
            {
                var entry = history
                    .Where(row => row.ApplicationId == exit.ApplicationId
                        && row.ToStageId == stage.Id
                        && row.OccurredAt < exit.OccurredAt)
                    .OrderByDescending(row => row.OccurredAt)
                    .Select(row => (DateTimeOffset?)row.OccurredAt)
                    .FirstOrDefault();

                var entryAt = entry
                    ?? (created.TryGetValue(exit.ApplicationId, out var at) ? at : exit.OccurredAt);

                var entryDate = DateOnly.FromDateTime(entryAt.UtcDateTime);
                var exitDate = DateOnly.FromDateTime(exit.OccurredAt.UtcDateTime);

                durations.Add(workingDays is null
                    ? BusinessDays.Between(entryDate, exitDate)
                    : await workingDays.BetweenAsync(
                        entryDate, exitDate, exit.OrganizationId, cancellationToken));
            }

            var within = durations.Count(days => days <= stage.SlaDays);

            var overdue = 0;

            foreach (var application in active.Where(row => row.CurrentStageId == stage.Id))
            {
                var age = workingDays is null
                    ? BusinessDays.Between(DateOnly.FromDateTime(application.CurrentSince.UtcDateTime), today)
                    : await workingDays.BetweenAsync(
                        DateOnly.FromDateTime(application.CurrentSince.UtcDateTime),
                        today,
                        application.OrganizationId,
                        cancellationToken);

                if (age > stage.SlaDays)
                {
                    overdue++;
                }
            }

            rows.Add(new SlaRow(
                stage.Key,
                stage.Name,
                stage.SlaDays,
                durations.Count,
                Median(durations),
                within,
                durations.Count == 0 ? 0 : (double)within / durations.Count,
                overdue));
        }

        await transaction.CommitAsync(cancellationToken);
        return new SlaReport(range.From, range.To, rows.Sum(row => row.Overdue), rows);
    }

    public async Task<RejectionReport> RejectionsAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken)
    {
        var (start, end) = Bounds(range);
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rejected = await db.PipelineStages.AsNoTracking()
            .Where(stage => stage.Kind == StageKind.Rejected)
            .Select(stage => stage.Id)
            .ToListAsync(cancellationToken);

        var transitionsQuery =
            from transition in db.StageTransitions.AsNoTracking()
            join application in db.Applications.AsNoTracking() on transition.ApplicationId equals application.Id
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            join unit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals unit.Id
            where rejected.Contains(transition.ToStageId)
                && transition.OccurredAt >= start
                && transition.OccurredAt < end
            select new
            {
                transition.FromStageId,
                transition.ReasonCode,
                unit.OrganizationId,
            };

        if (organizations is not null)
        {
            transitionsQuery = transitionsQuery.Where(row =>
                row.OrganizationId != null && organizations.Contains(row.OrganizationId.Value));
        }

        var transitions = await transitionsQuery
            .Select(row => new { row.FromStageId, row.ReasonCode })
            .ToListAsync(cancellationToken);

        var reasons = await db.RejectionReasons.AsNoTracking()
            .ToDictionaryAsync(reason => reason.Key, reason => reason.Name, cancellationToken);

        var stages = await db.PipelineStages.AsNoTracking()
            .Select(stage => new { stage.Id, stage.Key, stage.Name })
            .ToListAsync(cancellationToken);

        var byId = stages.ToDictionary(stage => stage.Id);

        var rows = transitions
            .GroupBy(transition => new { transition.ReasonCode, transition.FromStageId })
            .Select(group =>
            {
                var code = group.Key.ReasonCode ?? "—";
                var stage = group.Key.FromStageId is { } id && byId.TryGetValue(id, out var row) ? row : null;

                return new RejectionRow(
                    code,
                    reasons.GetValueOrDefault(code, code),
                    stage?.Key ?? "—",
                    stage?.Name ?? "—",
                    group.Count());
            })
            .OrderByDescending(row => row.Count)
            .ToList();

        await transaction.CommitAsync(cancellationToken);
        return new RejectionReport(range.From, range.To, transitions.Count, rows);
    }

    public async Task<TerminationReport> TerminationsAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var employeesQuery =
            from employee in db.Employees.AsNoTracking()
            join unit in db.OrgUnits.AsNoTracking() on employee.UnitId equals unit.Id
            where employee.Status == EmployeeStatus.Terminated
                && employee.TerminationDate != null
                && employee.TerminationDate >= range.From
                && employee.TerminationDate <= range.To
            select new { Employee = employee, unit.OrganizationId };

        if (organizations is not null)
        {
            employeesQuery = employeesQuery.Where(row =>
                row.OrganizationId != null && organizations.Contains(row.OrganizationId.Value));
        }

        var employees = await employeesQuery
            .Select(row => row.Employee)
            .ToListAsync(cancellationToken);

        var units = await db.OrgUnits.AsNoTracking()
            .ToDictionaryAsync(unit => unit.Id, unit => unit.Name, cancellationToken);

        var unitRows = employees
            .GroupBy(employee => employee.UnitId)
            .Select(group => new TerminationUnitRow(
                group.Key,
                units.GetValueOrDefault(group.Key, "—"),
                group.Count(employee => employee.TerminationKind == TerminationKind.Voluntary),
                group.Count(employee => employee.TerminationKind == TerminationKind.Involuntary),
                group.Count()))
            .OrderByDescending(row => row.Total)
            .ToList();

        var monthRows = employees
            .GroupBy(employee => employee.TerminationDate!.Value.ToString("yyyy-MM", CultureInfo.InvariantCulture))
            .Select(group => new TerminationMonthRow(
                group.Key,
                group.Count(employee => employee.TerminationKind == TerminationKind.Voluntary),
                group.Count(employee => employee.TerminationKind == TerminationKind.Involuntary),
                group.Count()))
            .OrderBy(row => row.Month)
            .ToList();

        var voluntary = employees.Count(employee => employee.TerminationKind == TerminationKind.Voluntary);
        var involuntary = employees.Count(employee => employee.TerminationKind == TerminationKind.Involuntary);

        await transaction.CommitAsync(cancellationToken);
        return new TerminationReport(
            range.From, range.To, voluntary, involuntary, employees.Count, unitRows, monthRows);
    }

    private static double Median(List<int> values)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        var sorted = values.OrderBy(value => value).ToList();
        var middle = sorted.Count / 2;

        return sorted.Count % 2 == 1
            ? sorted[middle]
            : (sorted[middle - 1] + sorted[middle]) / 2.0;
    }

    private async Task<List<CohortRow>> CohortAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken)
    {
        var (start, end) = Bounds(range);

        var query =
            from application in db.Applications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            join unit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals unit.Id
            where candidate.CreatedAt >= start && candidate.CreatedAt < end
            select new
            {
                application.Id,
                application.CurrentStageId,
                application.SourceChannelId,
                unit.OrganizationId,
            };

        if (organizations is not null)
        {
            query = query.Where(row =>
                row.OrganizationId != null && organizations.Contains(row.OrganizationId.Value));
        }

        return await query
            .Select(row => new CohortRow(row.Id, row.CurrentStageId, row.SourceChannelId))
            .ToListAsync(cancellationToken);
    }

    private sealed record CohortRow(Guid ApplicationId, Guid StageId, Guid SourceChannelId);

    private async Task<ContractContext> ContractContextAsync(
        IReadOnlyList<Contract> contracts,
        IReadOnlySet<Guid>? organizations,
        CancellationToken cancellationToken)
    {
        var applicationIds = contracts.Select(contract => contract.ApplicationId).Distinct().ToList();

        var applicationQuery =
            from application in db.Applications.AsNoTracking()
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            join unit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals unit.Id
            where applicationIds.Contains(application.Id)
            select new { Application = application, unit.OrganizationId };

        if (organizations is not null)
        {
            applicationQuery = applicationQuery.Where(row =>
                row.OrganizationId != null && organizations.Contains(row.OrganizationId.Value));
        }

        var applications = await applicationQuery
            .Select(row => row.Application)
            .ToDictionaryAsync(application => application.Id, cancellationToken);

        var vacancyIds = applications.Values.Select(application => application.VacancyId).Distinct().ToList();

        var vacancies = await db.Vacancies.AsNoTracking()
            .Where(vacancy => vacancyIds.Contains(vacancy.Id))
            .ToDictionaryAsync(vacancy => vacancy.Id, cancellationToken);

        var requestIds = vacancies.Values.Select(vacancy => vacancy.RequestId).Distinct().ToList();

        var approvals = await db.RequestApprovals.AsNoTracking()
            .Where(approval => requestIds.Contains(approval.RequestId)
                && approval.Decision == ApprovalDecision.Approved)
            .ToListAsync(cancellationToken);

        var approvedAt = approvals
            .GroupBy(approval => approval.RequestId)
            .ToDictionary(
                group => group.Key,
                group => group.OrderByDescending(approval => approval.Level)
                    .ThenByDescending(approval => approval.DecidedAt)
                    .First().DecidedAt);

        return new ContractContext(applications, vacancies, approvedAt);
    }

    private sealed record ContractContext(
        IReadOnlyDictionary<Guid, CandidateApplication> Applications,
        IReadOnlyDictionary<Guid, Vacancy> Vacancies,
        IReadOnlyDictionary<Guid, DateTimeOffset> ApprovedAt);

    private static (DateTimeOffset From, DateTimeOffset ToExclusive) Bounds(ReportRange range) =>
        (
            new DateTimeOffset(range.From.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            new DateTimeOffset(range.To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A report runs inside a tenant; none is bound.");
}
