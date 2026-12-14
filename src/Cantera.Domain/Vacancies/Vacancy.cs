namespace Cantera.Domain.Vacancies;

public enum VacancyStatus
{
    Open,
    Paused,
    ClosedFilled,
    ClosedAbandoned,
}

public enum VacancyVisibility
{
    Internal,
    External,
}

/// <summary>
/// JOB-02. What the vacancy published, frozen when it was created: name, purpose, description, band,
/// responsibilities, skills and documents. It is a copy and not a reference on purpose — a template
/// revised next month must not rewrite what candidates already read.
/// </summary>
public sealed record VacancySnapshot(
    string Name,
    string Purpose,
    string Description,
    decimal SalaryMin,
    decimal SalaryMax,
    int Version,
    IReadOnlyList<string> Responsibilities,
    IReadOnlyList<VacancySkill> Skills,
    IReadOnlyList<string> Documents,
    string PositionTitle,
    string UnitName)
{
    /// <summary>What an empty column would read as, for a row written before the snapshot existed.</summary>
    public static VacancySnapshot Empty { get; } = new(
        string.Empty, string.Empty, string.Empty, 0m, 0m, 1, [], [], [], string.Empty, string.Empty);
}

public sealed record VacancySkill(string Name, bool Required);

/// <summary>
/// JOB-01 and JOB-06. One chair with one or more openings, born from an approved request and a job
/// template. The snapshot is the vacancy's own copy of the text; the template id and version are
/// kept so a reader can see which text it was and where it came from.
/// </summary>
public sealed partial class Vacancy
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    /// <summary>The human folio: VAC, the year and an eight-digit sequence, unique per tenant.</summary>
    public string Folio { get; set; } = string.Empty;

    public Guid TenantId { get; set; }

    public Guid RequestId { get; set; }

    public Guid TemplateId { get; set; }

    public int TemplateVersion { get; set; }

    public VacancySnapshot TemplateSnapshot { get; set; } = VacancySnapshot.Empty;

    public Guid UnitId { get; set; }

    public Guid PositionId { get; set; }

    public short Openings { get; set; }

    public short FilledCount { get; set; }

    public VacancyVisibility Visibility { get; set; } = VacancyVisibility.External;

    public VacancyStatus Status { get; set; } = VacancyStatus.Open;

    public DateOnly? TargetDate { get; set; }

    public string? ClosedReason { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public List<VacancyChannel> Channels { get; } = [];
}
