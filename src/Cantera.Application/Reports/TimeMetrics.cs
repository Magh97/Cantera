namespace Cantera.Application.Reports;

/// <summary>V2-093. One stage of the time metrics.</summary>
public sealed record StageTimeRow(
    string StageKey,
    string StageName,
    int Count,
    double AverageDays,
    int MedianDays,
    int WithinSla,
    int Overdue,
    int SlaDays);

public sealed record ResponseTimeMetric(int Count, double AverageDays, int MedianDays);

public sealed record TimeToFillMetric(int Hires, double AverageDays);

/// <summary>V2-094. The SLA of one recruiter over the applications of their assigned requests.</summary>
public sealed record RecruiterSlaRow(
    Guid RecruiterId,
    string RecruiterName,
    int Exits,
    int WithinSla,
    int Overdue);

/// <summary>
/// V2-093. The time metrics of one range and organization: how long the first response took, how
/// old the active applications are, how long each stage took, and how long a hire took.
/// </summary>
public sealed record TimeMetricsReport(
    DateTimeOffset From,
    DateTimeOffset To,
    ResponseTimeMetric Response,
    IReadOnlyList<StageTimeRow> Aging,
    IReadOnlyList<StageTimeRow> Stages,
    TimeToFillMetric TimeToFill,
    IReadOnlyList<RecruiterSlaRow> Recruiters);

public interface ITimeMetricsDirectory
{
    Task<TimeMetricsReport> ReadAsync(
        ReportRange range,
        Guid? organizationId,
        Guid? recruiterId,
        CancellationToken cancellationToken);
}
