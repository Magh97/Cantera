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

public interface IReportDirectory
{
    Task<FunnelReport> FunnelAsync(ReportRange range, CancellationToken cancellationToken);

    Task<TimeToFillReport> TimeToFillAsync(ReportRange range, CancellationToken cancellationToken);

    Task<CostPerHireReport> CostPerHireAsync(ReportRange range, CancellationToken cancellationToken);

    Task<SourceReport> SourcesAsync(ReportRange range, CancellationToken cancellationToken);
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
