using Cantera.Application.Abstractions;
using Cantera.Application.Health;
using Cantera.Domain.Common;
using Cantera.Domain.Health;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Health;

/// <summary>
/// V2-031. The rule names one option, the procedure it opens and the priority that procedure gets.
/// The preview returns the active matches; the answer submission will use the same query to open
/// the procedures.
/// </summary>
public sealed class EfHealthRuleDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IClock clock) : IHealthRuleDirectory
{
    public async Task<IReadOnlyList<HealthRuleView>> ListAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rows = await db.HealthRules.AsNoTracking()
            .OrderBy(rule => rule.Name)
            .ToListAsync(cancellationToken);

        var questionIds = rows.Select(row => row.QuestionId).Distinct().ToList();
        var optionIds = rows.Select(row => row.OptionId).Distinct().ToList();

        var questions = await db.HealthQuestions.AsNoTracking()
            .Where(question => questionIds.Contains(question.Id))
            .ToDictionaryAsync(question => question.Id, question => question.Text, cancellationToken);
        var options = await db.HealthOptions.AsNoTracking()
            .Where(option => optionIds.Contains(option.Id))
            .ToDictionaryAsync(option => option.Id, option => option.Label, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return rows.Select(rule => ToView(
            rule,
            questions.GetValueOrDefault(rule.QuestionId, string.Empty),
            options.GetValueOrDefault(rule.OptionId, string.Empty))).ToList();
    }

    public async Task<HealthRuleView> CreateAsync(
        HealthRuleCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var key = Required(command.Key, "key", 40);
        var name = Required(command.Name, "name", 120);
        var procedure = Required(command.ProcedureKey, "procedureKey", 80);

        if (command.QuestionId is not { } questionId || command.OptionId is not { } optionId)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A rule names its question and option.",
                field: "optionId");
        }

        await EnsureOptionAsync(questionId, optionId, cancellationToken);

        var rule = new HealthRule
        {
            TenantId = TenantId(),
            Key = key,
            Name = name,
            QuestionId = questionId,
            OptionId = optionId,
            ProcedureKey = procedure,
            Priority = ParsePriority(command.Priority),
            AlertText = string.IsNullOrWhiteSpace(command.AlertText) ? null : command.AlertText.Trim(),
            Active = command.Active ?? true,
            CreatedAt = clock.UtcNow,
        };

        db.HealthRules.Add(rule);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That rule key already exists.",
                field: "key");
        }

        await audit.WriteAsync(
            entity: "health_rule",
            entityId: rule.Id,
            action: "create",
            before: null,
            after: new { key, questionId, optionId, procedure, priority = HealthWords.Priority(rule.Priority) },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await ReadAsync(rule.Id, cancellationToken);
    }

    public async Task<HealthRuleView> UpdateAsync(
        Guid id, HealthRuleCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rule = await db.HealthRules
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The health rule does not exist.");

        if (command.Key is not null)
        {
            rule.Key = Required(command.Key, "key", 40);
        }

        if (command.Name is not null)
        {
            rule.Name = Required(command.Name, "name", 120);
        }

        if (command.ProcedureKey is not null)
        {
            rule.ProcedureKey = Required(command.ProcedureKey, "procedureKey", 80);
        }

        if (command.QuestionId is { } questionId || command.OptionId is { } optionId)
        {
            var finalQuestion = command.QuestionId ?? rule.QuestionId;
            var finalOption = command.OptionId ?? rule.OptionId;
            await EnsureOptionAsync(finalQuestion, finalOption, cancellationToken);
            rule.QuestionId = finalQuestion;
            rule.OptionId = finalOption;
        }

        if (command.Priority is not null)
        {
            rule.Priority = ParsePriority(command.Priority);
        }

        if (command.AlertText is not null)
        {
            rule.AlertText = string.IsNullOrWhiteSpace(command.AlertText) ? null : command.AlertText.Trim();
        }

        if (command.Active is { } active)
        {
            rule.Active = active;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That rule key already exists.",
                field: "key");
        }

        await audit.WriteAsync(
            entity: "health_rule",
            entityId: rule.Id,
            action: "update",
            before: null,
            after: new
            {
                key = rule.Key,
                questionId = rule.QuestionId,
                optionId = rule.OptionId,
                procedure = rule.ProcedureKey,
                priority = HealthWords.Priority(rule.Priority),
                active = rule.Active,
            },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await ReadAsync(id, cancellationToken);
    }

    public async Task<IReadOnlyList<HealthRulePreviewView>> PreviewAsync(
        Guid questionId, Guid optionId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rows = await db.HealthRules.AsNoTracking()
            .Where(rule => rule.Active && rule.QuestionId == questionId && rule.OptionId == optionId)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return rows
            .OrderByDescending(rule => rule.Priority)
            .Select(rule => new HealthRulePreviewView(
                rule.Id,
                rule.Key,
                rule.ProcedureKey,
                HealthWords.Priority(rule.Priority),
                rule.AlertText))
            .ToList();
    }

    private async Task<HealthRuleView> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rule = await db.HealthRules.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The health rule does not exist.");

        var question = await db.HealthQuestions.AsNoTracking()
            .SingleAsync(row => row.Id == rule.QuestionId, cancellationToken);
        var option = await db.HealthOptions.AsNoTracking()
            .SingleAsync(row => row.Id == rule.OptionId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return ToView(rule, question.Text, option.Label);
    }

    private static HealthRuleView ToView(
        HealthRule rule, string questionText, string optionLabel) => new(
        rule.Id,
        rule.Key,
        rule.Name,
        rule.QuestionId,
        questionText,
        rule.OptionId,
        optionLabel,
        rule.ProcedureKey,
        HealthWords.Priority(rule.Priority),
        rule.AlertText,
        rule.Active);

    private async Task EnsureOptionAsync(
        Guid questionId, Guid optionId, CancellationToken cancellationToken)
    {
        var belongs = await db.HealthOptions.AsNoTracking()
            .AnyAsync(option => option.Id == optionId && option.QuestionId == questionId, cancellationToken);

        if (!belongs)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The option does not belong to the question.",
                field: "optionId");
        }
    }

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

    private static HealthProcedurePriority ParsePriority(string? value) => (value ?? "medium").Trim() switch
    {
        "low" => HealthProcedurePriority.Low,
        "medium" => HealthProcedurePriority.Medium,
        "high" => HealthProcedurePriority.High,
        _ => throw new DomainException(
            ErrorCodes.ValidationFailed,
            "The priority is low, medium or high.",
            field: "priority"),
    };

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A health rule is edited inside a tenant; none is bound.");
}
