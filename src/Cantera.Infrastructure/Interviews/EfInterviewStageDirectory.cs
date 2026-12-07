using Cantera.Application.Abstractions;
using Cantera.Application.Interviews;
using Cantera.Domain.Common;
using Cantera.Domain.Interviews;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Interviews;

/// <summary>
/// V2-055. The stages of a job profile. A template with no rows reads the global catalog; the CRUD
/// writes the template's own rows and a template may have its own list without losing the default.
/// </summary>
public sealed class EfInterviewStageDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IClock clock) : IInterviewStageDirectory
{
    public async Task<IReadOnlyList<InterviewStageView>> ListAsync(
        Guid templateId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        await RequireTemplateAsync(templateId, cancellationToken);
        var rows = await ReadAsync(templateId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return rows.Count > 0
            ? rows
            : InterviewStageCatalog.Default
                .Select(stage => new InterviewStageView(
                    null, stage.Key, stage.Name, stage.Position, stage.EvaluatorLevel, stage.Required, true, false))
                .ToList();
    }

    public async Task<InterviewStageView> CreateAsync(
        Guid templateId, InterviewStageCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        await RequireTemplateAsync(templateId, cancellationToken);

        var stage = new InterviewStage
        {
            TenantId = TenantId(),
            TemplateId = templateId,
            Key = Required(command.Key, "key", 40),
            Name = Required(command.Name, "name", 120),
            Position = Position(command.Position),
            EvaluatorLevel = EvaluatorLevel(command.EvaluatorLevel),
            Required = command.Required ?? true,
            Active = command.Active ?? true,
            CreatedAt = clock.UtcNow,
        };

        db.InterviewStages.Add(stage);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "That stage key already exists in this template.", field: "key");
        }

        await audit.WriteAsync(
            entity: "interview_stage",
            entityId: stage.Id,
            action: "create",
            before: null,
            after: new { stage.Key, stage.Name, stage.Position, stage.EvaluatorLevel, stage.Required, stage.Active },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(stage);
    }

    public async Task<InterviewStageView> UpdateAsync(
        Guid id, InterviewStageCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var stage = await db.InterviewStages
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The interview stage does not exist.");

        if (command.Key is not null)
        {
            stage.Key = Required(command.Key, "key", 40);
        }

        if (command.Name is not null)
        {
            stage.Name = Required(command.Name, "name", 120);
        }

        if (command.Position is not null)
        {
            stage.Position = Position(command.Position);
        }

        if (command.EvaluatorLevel is not null)
        {
            stage.EvaluatorLevel = EvaluatorLevel(command.EvaluatorLevel);
        }

        if (command.Required is { } required)
        {
            stage.Required = required;
        }

        if (command.Active is { } active)
        {
            stage.Active = active;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "That stage key already exists in this template.", field: "key");
        }

        await audit.WriteAsync(
            entity: "interview_stage",
            entityId: stage.Id,
            action: "update",
            before: null,
            after: new { stage.Key, stage.Name, stage.Position, stage.EvaluatorLevel, stage.Required, stage.Active },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(stage);
    }

    public async Task<InterviewStageView> DeactivateAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var stage = await db.InterviewStages
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The interview stage does not exist.");

        stage.Active = false;

        await audit.WriteAsync(
            entity: "interview_stage",
            entityId: stage.Id,
            action: "deactivate",
            before: new { active = true },
            after: new { active = false },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(stage);
    }

    private async Task<List<InterviewStageView>> ReadAsync(Guid templateId, CancellationToken cancellationToken) =>
        await db.InterviewStages.AsNoTracking()
            .Where(stage => stage.TemplateId == templateId)
            .OrderBy(stage => stage.Position)
            .Select(stage => new InterviewStageView(
                stage.Id, stage.Key, stage.Name, stage.Position, stage.EvaluatorLevel, stage.Required, stage.Active, true))
            .ToListAsync(cancellationToken);

    private async Task RequireTemplateAsync(Guid templateId, CancellationToken cancellationToken)
    {
        var exists = await db.JobTemplates.AsNoTracking()
            .AnyAsync(template => template.Id == templateId, cancellationToken);

        if (!exists)
        {
            throw new DomainException(ErrorCodes.NotFound, "The job template does not exist.", field: "templateId");
        }
    }

    private static InterviewStageView ToView(InterviewStage stage) => new(
        stage.Id, stage.Key, stage.Name, stage.Position, stage.EvaluatorLevel, stage.Required, stage.Active, true);

    private static string Required(string? value, string field, int maxLength)
    {
        var trimmed = (value ?? string.Empty).Trim();

        if (trimmed.Length == 0 || trimmed.Length > maxLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The field is required and at most {maxLength} characters.",
                field: field);
        }

        return trimmed;
    }

    private static short EvaluatorLevel(short? value)
    {
        if (value is not { } level || level is < 1 or > 10)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The evaluator level is between 1 and 10.", field: "evaluatorLevel");
        }

        return level;
    }

    private static short Position(short? value)
    {
        if (value is not { } position || position is < 1 or > 20)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The position is between 1 and 20.", field: "position");
        }

        return position;
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("Interview stages are edited inside a tenant; none is bound.");
}
