using Cantera.Application.Abstractions;
using Cantera.Application.Offers;
using Cantera.Application.Reports;
using Cantera.Domain.Contracts;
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
    ICurrentTenant currentTenant) : IReportDirectory
{
    public async Task<FunnelReport> FunnelAsync(ReportRange range, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var stages = await db.PipelineStages.AsNoTracking()
            .Where(stage => stage.Kind == StageKind.Active)
            .OrderBy(stage => stage.Position)
            .ToListAsync(cancellationToken);

        var cohort = await CohortAsync(range, cancellationToken);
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

    public async Task<TimeToFillReport> TimeToFillAsync(ReportRange range, CancellationToken cancellationToken)
    {
        var (from, to) = Bounds(range);
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var contracts = await db.Contracts.AsNoTracking()
            .Where(contract => contract.RegisteredAt >= from && contract.RegisteredAt < to)
            .ToListAsync(cancellationToken);

        var context = await ContractContextAsync(contracts, cancellationToken);
        var entries = new List<(Guid VacancyId, string Title, int Days)>();

        foreach (var contract in contracts)
        {
            if (!context.Applications.TryGetValue(contract.ApplicationId, out var application)
                || !context.Vacancies.TryGetValue(application.VacancyId, out var vacancy)
                || !context.ApprovedAt.TryGetValue(vacancy.RequestId, out var approvedAt))
            {
                continue;
            }

            var days = BusinessDays.Between(
                DateOnly.FromDateTime(approvedAt.UtcDateTime),
                DateOnly.FromDateTime(contract.RegisteredAt.UtcDateTime));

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

    public async Task<CostPerHireReport> CostPerHireAsync(ReportRange range, CancellationToken cancellationToken)
    {
        var (from, to) = Bounds(range);
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var contracts = await db.Contracts.AsNoTracking()
            .Where(contract => contract.RegisteredAt >= from && contract.RegisteredAt < to)
            .ToListAsync(cancellationToken);

        var context = await ContractContextAsync(contracts, cancellationToken);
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

    public async Task<SourceReport> SourcesAsync(ReportRange range, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var cohort = await CohortAsync(range, cancellationToken);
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

    private async Task<List<CohortRow>> CohortAsync(ReportRange range, CancellationToken cancellationToken)
    {
        var (start, end) = Bounds(range);

        return await (
            from application in db.Applications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            where candidate.CreatedAt >= start && candidate.CreatedAt < end
            select new CohortRow(
                application.Id,
                application.CurrentStageId,
                application.SourceChannelId)).ToListAsync(cancellationToken);
    }

    private sealed record CohortRow(Guid ApplicationId, Guid StageId, Guid SourceChannelId);

    private async Task<ContractContext> ContractContextAsync(
        IReadOnlyList<Contract> contracts, CancellationToken cancellationToken)
    {
        var applicationIds = contracts.Select(contract => contract.ApplicationId).Distinct().ToList();

        var applications = await db.Applications.AsNoTracking()
            .Where(application => applicationIds.Contains(application.Id))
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
