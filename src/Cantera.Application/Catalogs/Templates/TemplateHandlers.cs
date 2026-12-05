using Cantera.Application.Abstractions;
using Cantera.Application.Org;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;

namespace Cantera.Application.Catalogs.Templates;

public sealed record TemplateSkillView(string Name, bool Required);

public sealed record TemplateView(
    Guid Id,
    string Name,
    string Purpose,
    string Description,
    Guid UnitId,
    Guid PositionId,
    string PositionTitle,
    decimal SalaryMin,
    decimal SalaryMax,
    int Version,
    bool Active,
    IReadOnlyList<string> Responsibilities,
    IReadOnlyList<TemplateSkillView> Skills,
    /// <summary>How many hiring documents the checklist asks for; the list shows it per template.</summary>
    int DocumentCount,
    /// <summary>The documents themselves, because a vacancy freezes the checklist with the text.</summary>
    IReadOnlyList<string> Documents);

public sealed record TemplateSkillDraft(string? Name, bool Required);

/// <summary>The whole content of a template. A create and an edit both send it complete.</summary>
public sealed record TemplateDraft(
    string? Name,
    string? Purpose,
    string? Description,
    Guid PositionId,
    decimal SalaryMin,
    decimal SalaryMax,
    IReadOnlyList<string>? Responsibilities,
    IReadOnlyList<TemplateSkillDraft>? Skills);

/// <summary>
/// Templates are versioned rows, not edited documents: a revision inserts version n+1 and
/// retires version n in the same transaction. The old row stays readable, because a vacancy
/// published last month cites the text it was published with.
/// </summary>
public interface ITemplateDirectory
{
    Task<IReadOnlyList<TemplateView>> ListActiveAsync(CancellationToken cancellationToken);

    Task<TemplateView?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<TemplateView> AddAsync(JobTemplate draft, CancellationToken cancellationToken);

    /// <summary>Retires the version with that id and inserts its successor, atomically.</summary>
    Task<TemplateView> ReviseAsync(Guid retiredId, JobTemplate successor, CancellationToken cancellationToken);

    /// <summary>TPL-12. An independent copy at version 1, parts and documents included.</summary>
    Task<TemplateView> CloneAsync(Guid id, Guid? authorId, CancellationToken cancellationToken);
}

/// <summary>
/// TPL-01 to TPL-06. The band is checked here as well as in the table: the table refuses the
/// impossible and the API refuses it with the code the client knows, so the screen can put the
/// message on the field instead of showing a database error.
/// </summary>
public sealed class TemplateHandlers(
    ITemplateDirectory templates,
    IPositionDirectory positions,
    ICurrentTenant currentTenant)
{
    public async Task<IReadOnlyList<TemplateView>> ListAsync(CancellationToken cancellationToken) =>
        await templates.ListActiveAsync(cancellationToken);

    public async Task<TemplateView> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await templates.FindAsync(id, cancellationToken)
        ?? throw new DomainException(ErrorCodes.NotFound, "The template does not exist.");

    public async Task<TemplateView> CreateAsync(Guid? authorId, TemplateDraft draft, CancellationToken cancellationToken)
    {
        var template = new JobTemplate
        {
            TenantId = TenantId(),
            CreatedBy = authorId,
            UpdatedBy = authorId,
        };

        await ApplyAsync(template, draft, cancellationToken);

        return await templates.AddAsync(template, cancellationToken);
    }

    public async Task<TemplateView> ReviseAsync(
        Guid id, Guid? authorId, TemplateDraft draft, CancellationToken cancellationToken)
    {
        var current = await templates.FindAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The template does not exist.");

        if (!current.Active)
        {
            throw new DomainException(ErrorCodes.Conflict, "This version is retired already. Edit the active one.");
        }

        var successor = new JobTemplate
        {
            TenantId = TenantId(),
            CreatedBy = authorId,
            UpdatedBy = authorId,
            Version = current.Version + 1,
        };

        await ApplyAsync(successor, draft with { Name = draft.Name ?? current.Name }, cancellationToken);

        return await templates.ReviseAsync(current.Id, successor, cancellationToken);
    }

    public Task<TemplateView> CloneAsync(Guid id, Guid? authorId, CancellationToken cancellationToken) =>
        templates.CloneAsync(id, authorId, cancellationToken);

    private async Task ApplyAsync(JobTemplate template, TemplateDraft draft, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The template needs a name.", field: "name");
        }

        if (string.IsNullOrWhiteSpace(draft.Purpose))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The template needs a purpose.", field: "purpose");
        }

        if (string.IsNullOrWhiteSpace(draft.Description))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The description is required.", field: "description");
        }

        if (draft.SalaryMin <= 0 || draft.SalaryMax < draft.SalaryMin)
        {
            throw new DomainException(
                ErrorCodes.SalaryBandInvalid,
                "The maximum must be at least the minimum, and both must be positive.",
                field: draft.SalaryMax < draft.SalaryMin ? "salaryMax" : "salaryMin");
        }

        var responsibilities = (draft.Responsibilities ?? [])
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => line.Trim())
            .ToList();

        if (responsibilities.Count == 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A template needs at least one responsibility.",
                field: "responsibilities");
        }

        var position = await positions.FindAsync(draft.PositionId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The position does not exist.", field: "positionId");

        if (!position.Active)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The position is not active.", field: "positionId");
        }

        template.Name = draft.Name.Trim();
        template.Purpose = draft.Purpose.Trim();
        template.Description = draft.Description.Trim();
        template.UnitId = position.UnitId;
        template.PositionId = position.Id;
        template.SalaryMin = draft.SalaryMin;
        template.SalaryMax = draft.SalaryMax;

        template.Responsibilities.Clear();
        for (var index = 0; index < responsibilities.Count; index++)
        {
            template.Responsibilities.Add(new JobTemplateResponsibility
            {
                TenantId = template.TenantId,
                Position = (short)(index + 1),
                Text = responsibilities[index],
            });
        }

        template.Skills.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var skill in draft.Skills ?? [])
        {
            var name = skill.Name?.Trim();

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new DomainException(ErrorCodes.ValidationFailed, "A skill needs a name.", field: "skills");
            }

            if (!seen.Add(name))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    $"The skill '{name}' appears twice; one line per skill.",
                    field: "skills");
            }

            template.Skills.Add(new JobTemplateSkill
            {
                TenantId = template.TenantId,
                Name = name,
                Required = skill.Required,
            });
        }
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A template lives inside a tenant; none is bound.");
}



