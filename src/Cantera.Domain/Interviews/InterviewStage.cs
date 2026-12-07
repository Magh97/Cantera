namespace Cantera.Domain.Interviews;

/// <summary>
/// V2-055. One interview stage of one job profile (template): the order it happens in, whether it is
/// required before moving on, and the name the interview shows. A template without its own stages
/// falls back to the catalog below.
/// </summary>
public sealed class InterviewStage
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid TemplateId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public short Position { get; set; }

    /// <summary>V2-056. The hierarchy level that evaluates this stage: 1 is the direct manager.</summary>
    public short EvaluatorLevel { get; set; } = 1;

    public bool Required { get; set; } = true;

    public bool Active { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>V2-055. The global stages a template without its own configuration offers.</summary>
public static class InterviewStageCatalog
{
    public static readonly IReadOnlyList<(string Key, string Name, short Position, short EvaluatorLevel, bool Required)> Default =
    [
        ("screening", "Filtro", 1, 1, true),
        ("technical", "Entrevista técnica", 2, 1, true),
        ("final", "Entrevista final", 3, 2, true),
    ];
}
