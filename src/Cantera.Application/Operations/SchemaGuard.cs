namespace Cantera.Application.Operations;

/// <summary>
/// SYS-04. A binary older than the database is the one direction that cannot be migrated: the
/// schema already has a column or table this build never heard of, and starting would serve rows it
/// cannot model. The check is a set difference, not a version number, because migration ids are
/// what the history table actually records.
/// </summary>
public static class SchemaGuard
{
    /// <summary>The applied migrations the binary does not know, ordered for the log line.</summary>
    public static IReadOnlyList<string> Ahead(
        IEnumerable<string> applied,
        IEnumerable<string> known)
    {
        var knownIds = known.ToHashSet(StringComparer.Ordinal);

        return applied
            .Where(id => !knownIds.Contains(id))
            .Order(StringComparer.Ordinal)
            .ToList();
    }
}
