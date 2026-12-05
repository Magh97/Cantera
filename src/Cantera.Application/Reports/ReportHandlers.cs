using Cantera.Application.Abstractions;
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
    Task<FunnelReport> FunnelAsync(ReportRange range, CancellationToken cancellationToken);

    Task<TimeToFillReport> TimeToFillAsync(ReportRange range, CancellationToken cancellationToken);

    Task<CostPerHireReport> CostPerHireAsync(ReportRange range, CancellationToken cancellationToken);

    Task<SourceReport> SourcesAsync(ReportRange range, CancellationToken cancellationToken);

    Task<SlaReport> SlaAsync(ReportRange range, CancellationToken cancellationToken);

    Task<RejectionReport> RejectionsAsync(ReportRange range, CancellationToken cancellationToken);

    Task<TerminationReport> TerminationsAsync(ReportRange range, CancellationToken cancellationToken);
}

/// <summary>
/// T-109, RPT-01 to RPT-04. The range is validated once for all four reports: a start after the end
/// is a field error, and more than a year is refused because a report nobody can read is not a
/// report. The default is the last thirty days.
/// </summary>
public sealed class ReportHandlers(IReportDirectory reports, IClock clock)
{
    public Task<FunnelReport> FunnelAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        reports.FunnelAsync(Range(from, to), cancellationToken);

    public Task<TimeToFillReport> TimeToFillAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        reports.TimeToFillAsync(Range(from, to), cancellationToken);

    public Task<CostPerHireReport> CostPerHireAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        reports.CostPerHireAsync(Range(from, to), cancellationToken);

    public Task<SourceReport> SourcesAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        reports.SourcesAsync(Range(from, to), cancellationToken);

    public Task<SlaReport> SlaAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        reports.SlaAsync(Range(from, to), cancellationToken);

    public Task<RejectionReport> RejectionsAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        reports.RejectionsAsync(Range(from, to), cancellationToken);

    public Task<TerminationReport> TerminationsAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken) =>
        reports.TerminationsAsync(Range(from, to), cancellationToken);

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

        if (end.DayNumber - start.DayNumber > 366)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The range is at most a year.", field: "from");
        }

        return new ReportRange(start, end);
    }
}
