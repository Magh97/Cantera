namespace Cantera.Infrastructure.Reports;

/// <summary>
/// The instant an application entered each stage, indexed once per report. The SLA and the time
/// metrics both answer "the last entry into this stage before that exit"; filtering the flat
/// transition list for every exit made them quadratic, and at 50,000 applications they did not
/// finish inside the request timeout (NFR-1.4).
/// </summary>
internal static class StageEntries
{
    public static Dictionary<(Guid ApplicationId, Guid ToStageId), List<DateTimeOffset>> Build(
        IEnumerable<(Guid ApplicationId, Guid ToStageId, DateTimeOffset OccurredAt)> history) =>
        history
            .GroupBy(row => (row.ApplicationId, row.ToStageId))
            .ToDictionary(
                group => group.Key,
                group => group.Select(row => row.OccurredAt).OrderBy(at => at).ToList());

    public static DateTimeOffset? LastBefore(
        Dictionary<(Guid ApplicationId, Guid ToStageId), List<DateTimeOffset>> entries,
        Guid applicationId,
        Guid stageId,
        DateTimeOffset exitAt)
    {
        if (!entries.TryGetValue((applicationId, stageId), out var times))
        {
            return null;
        }

        for (var index = times.Count - 1; index >= 0; index--)
        {
            if (times[index] < exitAt)
            {
                return times[index];
            }
        }

        return null;
    }
}
