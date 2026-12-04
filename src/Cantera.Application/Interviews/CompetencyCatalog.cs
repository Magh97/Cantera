namespace Cantera.Application.Interviews;

/// <summary>
/// ITV-04 and SCHEMA.md section 6. The five competencies every tenant is born with. The weights sum
/// to 1; a tenant edits them, and the next scorecard uses the new weights while the stored ones keep
/// the number they were computed with.
/// </summary>
public static class CompetencyCatalog
{
    public static readonly IReadOnlyList<(string Key, string Name, decimal Weight, short Position)> FixedCompetencies =
    [
        ("technical", "Conocimiento técnico", 0.30m, 1),
        ("problem_solving", "Resolución de problemas", 0.25m, 2),
        ("communication", "Comunicación", 0.20m, 3),
        ("collaboration", "Colaboración", 0.15m, 4),
        ("ownership", "Responsabilidad", 0.10m, 5),
    ];
}
