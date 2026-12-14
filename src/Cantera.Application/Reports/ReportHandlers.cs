using Cantera.Application.Abstractions;
using Cantera.Application.Org.Organizations;
using Cantera.Domain.Common;

namespace Cantera.Application.Reports;

/// <summary>RPT-01 to RPT-04. One inclusive range, expressed as the two dates the screen sends.</summary>
public sealed record ReportRange(DateOnly From, DateOnly To);

public sealed record FunnelRow(
    string StageKey, string StageName, short Position, int Count, double? Conversion);

public sealed record FunnelReport(
    DateOnly From, DateOnly To, int Total, IReadOnlyList<FunnelRow> Stages);

public sealed record TimeToFillRow(
    Guid VacancyId, string VacancyTitle, int Hires, double AverageBusinessDays);

public sealed record TimeToFillReport(
    DateOnly From, DateOnly To, int Hires, double AverageBusinessDays, IReadOnlyList<TimeToFillRow> Vacancies);

public sealed record CostPerHireRow(
    Guid VacancyId, string VacancyTitle, int Hires, decimal Cost, decimal CostPerHire);

public sealed record CostPerHireReport(
    DateOnly From, DateOnly To, int Hires, decimal TotalCost, decimal CostPerHire, IReadOnlyList<CostPerHireRow> Vacancies);

public sealed record SourceRow(
    Guid ChannelId, string ChannelName, int Applications, int Interviews, int Hires, double HireRate);

public sealed record SourceReport(
    DateOnly From, DateOnly To, int Applications, IReadOnlyList<SourceRow> Sources);

public sealed record SlaRow(
    string StageKey,
    string StageName,
    short TargetDays,
    int Applications,
    double MedianActualDays,
    int WithinTarget,
    double WithinRate,
    int Overdue);

public sealed record SlaReport(DateOnly From, DateOnly To, int Overdue, IReadOnlyList<SlaRow> Stages);

public sealed record RejectionRow(
    string ReasonCode, string ReasonName, string StageKey, string StageName, int Count);

public sealed record RejectionReport(DateOnly From, DateOnly To, int Total, IReadOnlyList<RejectionRow> Rejections);

public sealed record TerminationUnitRow(
    Guid UnitId, string UnitName, int Voluntary, int Involuntary, int Total);

public sealed record TerminationMonthRow(string Month, int Voluntary, int Involuntary, int Total);

public sealed record TerminationReport(
    DateOnly From,
    DateOnly To,
    int Voluntary,
    int Involuntary,
    int Total,
    IReadOnlyList<TerminationUnitRow> Units,
    IReadOnlyList<TerminationMonthRow> Months);

public interface IReportDirectory
{
    Task<FunnelReport> FunnelAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken);

    Task<TimeToFillReport> TimeToFillAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken);

    Task<CostPerHireReport> CostPerHireAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken);

    Task<SourceReport> SourcesAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken);

    Task<SlaReport> SlaAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken);

    Task<RejectionReport> RejectionsAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken);

    Task<TerminationReport> TerminationsAsync(
        ReportRange range, IReadOnlySet<Guid>? organizations, CancellationToken cancellationToken);
}

/// <summary>
/// T-109, RPT-01 to RPT-04. The range is validated once for all four reports: a start after the end
/// is a field error, and more than 24 months is refused because a report nobody can read is not a
/// report. The default is the last thirty days. The cap follows NFR-1.4: the retention window and the
/// widest report are the same 24 months, so a range that covers every retained record is legal.
/// </summary>
public sealed class ReportHandlers(
    IReportDirectory reports,
    ITimeMetricsDirectory times,
    ITimeMetricsExport timeExport,
    OrganizationScopeContext visible,
    IClock clock)
{
    public async Task<FunnelReport> FunnelAsync(
        DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await reports.FunnelAsync(Range(from, to), await visible.AllowedAsync(cancellationToken), cancellationToken);

    public async Task<TimeToFillReport> TimeToFillAsync(
        DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await reports.TimeToFillAsync(Range(from, to), await visible.AllowedAsync(cancellationToken), cancellationToken);

    public async Task<CostPerHireReport> CostPerHireAsync(
        DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await reports.CostPerHireAsync(Range(from, to), await visible.AllowedAsync(cancellationToken), cancellationToken);

    public async Task<SourceReport> SourcesAsync(
        DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await reports.SourcesAsync(Range(from, to), await visible.AllowedAsync(cancellationToken), cancellationToken);

    public async Task<SlaReport> SlaAsync(
        DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await reports.SlaAsync(Range(from, to), await visible.AllowedAsync(cancellationToken), cancellationToken);

    public async Task<RejectionReport> RejectionsAsync(
        DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await reports.RejectionsAsync(Range(from, to), await visible.AllowedAsync(cancellationToken), cancellationToken);

    public async Task<TimeMetricsReport> TimeMetricsAsync(
        DateOnly? from, DateOnly? to, Guid? organizationId, Guid? recruiterId, CancellationToken cancellationToken)
    {
        var allowed = await visible.AllowedAsync(cancellationToken);

        if (organizationId is { } id && allowed is not null && !allowed.Contains(id))
        {
            throw new Cantera.Domain.Common.DomainException(
                Cantera.Domain.Common.ErrorCodes.NotFound, "The organization does not exist.");
        }

        return await times.ReadAsync(Range(from, to), organizationId, recruiterId, cancellationToken);
    }

    public async Task<TimeMetricsReportFile> ExportTimeMetricsAsync(
        DateOnly? from, DateOnly? to, Guid? organizationId, Guid? recruiterId, CancellationToken cancellationToken)
    {
        var allowed = await visible.AllowedAsync(cancellationToken);

        if (organizationId is { } id && allowed is not null && !allowed.Contains(id))
        {
            throw new Cantera.Domain.Common.DomainException(
                Cantera.Domain.Common.ErrorCodes.NotFound, "The organization does not exist.");
        }

        return await timeExport.ExportAsync(Range(from, to), organizationId, recruiterId, cancellationToken);
    }

    public async Task<TerminationReport> TerminationsAsync(
        DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        await reports.TerminationsAsync(Range(from, to), await visible.AllowedAsync(cancellationToken), cancellationToken);

    private ReportRange Range(DateOnly? from, DateOnly? to)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var end = to ?? today;
        var start = from ?? end.AddDays(-29);

        if (start > end)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The start date is before the end date.", field: "from");
        }

        if (end > start.AddMonths(24))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The range is at most 24 months.", field: "from");
        }

        return new ReportRange(start, end);
    }
}
