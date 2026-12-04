namespace Cantera.Application.Pipeline;

/// <summary>
/// PIP-03. The declared moves of the pipeline, keyed by the stable stage keys. A tenant may rename a
/// column or move it, but the graph is the product's: Recepción goes to Filtro, not to Oferta.
/// </summary>
public static class PipelineTransitions
{
    private static readonly Dictionary<string, string[]> Allowed = new(StringComparer.Ordinal)
    {
        ["received"] = ["screening", "withdrawn"],
        ["screening"] = ["interview", "rejected", "withdrawn"],
        ["interview"] = ["finalist", "rejected", "withdrawn"],
        ["finalist"] = ["offer", "rejected", "withdrawn"],
        ["offer"] = ["hired", "rejected", "withdrawn"],
        ["hired"] = [],
        ["rejected"] = [],
        ["withdrawn"] = [],
    };

    public static IReadOnlyList<string> AllowedFrom(string stageKey) =>
        Allowed.TryGetValue(stageKey, out var destinations) ? destinations : [];

    public static bool CanMove(string fromKey, string toKey) =>
        AllowedFrom(fromKey).Contains(toKey, StringComparer.Ordinal);
}
