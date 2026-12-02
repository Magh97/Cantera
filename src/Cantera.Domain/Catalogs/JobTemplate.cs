namespace Cantera.Domain.Catalogs;

/// <summary>
/// TPL-01 to TPL-05. The template a vacancy is born from: what the job is for, what it costs,
/// which chair it fills and what the person will be asked to do. It is versioned rather than
/// edited (TPL-06), because a vacancy already published must keep the text it was published
/// with — a template that mutates under a live vacancy rewrites history.
/// </summary>
public sealed class JobTemplate
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid UnitId { get; set; }

    public Guid PositionId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Purpose { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    /// <summary>Gross monthly minimum, in the tenant's currency. Money is numeric(19,4), never a double.</summary>
    public decimal SalaryMin { get; set; }

    public decimal SalaryMax { get; set; }

    public int Version { get; set; } = 1;

    public bool Active { get; set; } = true;

    public Guid? CreatedBy { get; set; }

    public Guid? UpdatedBy { get; set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public List<JobTemplateResponsibility> Responsibilities { get; } = [];

    public List<JobTemplateSkill> Skills { get; } = [];
}

/// <summary>A line of the job description. The order is the order it is read in, so it is stored.</summary>
public sealed class JobTemplateResponsibility
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid TemplateId { get; set; }

    public short Position { get; set; }

    public string Text { get; set; } = string.Empty;
}

/// <summary>A skill the role asks for. Required means the screening can knock out on it (T-022).</summary>
public sealed class JobTemplateSkill
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid TemplateId { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool Required { get; set; } = true;
}
