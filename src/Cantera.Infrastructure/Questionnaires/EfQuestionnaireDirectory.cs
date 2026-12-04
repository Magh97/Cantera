using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;
using Cantera.Application.Questionnaires;
using Cantera.Domain.Common;
using Cantera.Domain.Questionnaires;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Questionnaires;

/// <summary>
/// SCR-01, SCR-02 and SCR-08. Reads the catalogue and writes the tree. A questionnaire attached to a
/// vacancy is in use; editing it creates the next version and leaves the old one untouched, so the
/// application that answered version 1 keeps answering version 1.
/// </summary>
public sealed class EfQuestionnaireDirectory(CanteraDbContext db, ICurrentTenant currentTenant) : IQuestionnaireDirectory
{
    public async Task<IReadOnlyList<QuestionnaireListItem>> ListAsync(
        QuestionnaireScope? scope, Guid? jobTemplateId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var query = db.Questionnaires.AsNoTracking();

        if (scope is { } wanted)
        {
            query = query.Where(questionnaire => questionnaire.Scope == wanted);
        }

        if (jobTemplateId is { } template)
        {
            query = query.Where(questionnaire => questionnaire.JobTemplateId == template);
        }

        var rows = await query
            .OrderBy(questionnaire => questionnaire.Name)
            .ThenByDescending(questionnaire => questionnaire.Version)
            .ToListAsync(cancellationToken);

        var ids = rows.Select(questionnaire => questionnaire.Id).ToList();

        var questionCounts = await db.QuestionnaireQuestions.AsNoTracking()
            .Where(question => ids.Contains(question.QuestionnaireId))
            .GroupBy(question => question.QuestionnaireId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Key, row => row.Count, cancellationToken);

        var conditionCounts = await (
            from condition in db.QuestionnaireConditions.AsNoTracking()
            join question in db.QuestionnaireQuestions.AsNoTracking() on condition.QuestionId equals question.Id
            where ids.Contains(question.QuestionnaireId)
            group condition by question.QuestionnaireId into grouped
            select new { QuestionnaireId = grouped.Key, Count = grouped.Count() })
            .ToDictionaryAsync(row => row.QuestionnaireId, row => row.Count, cancellationToken);

        var inUse = (await db.VacancyQuestionnaires.AsNoTracking()
                .Where(link => ids.Contains(link.QuestionnaireId))
                .Select(link => link.QuestionnaireId)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();

        await transaction.CommitAsync(cancellationToken);

        return rows
            .Select(questionnaire => new QuestionnaireListItem(
                questionnaire.Id,
                QuestionnaireWords.ToDatabase(questionnaire.Scope),
                questionnaire.JobTemplateId,
                questionnaire.Name,
                questionnaire.Version,
                questionnaire.Active,
                questionCounts.GetValueOrDefault(questionnaire.Id),
                conditionCounts.GetValueOrDefault(questionnaire.Id),
                inUse.Contains(questionnaire.Id)))
            .ToList();
    }

    public async Task<QuestionnaireView?> GetAsync(Guid questionnaireId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var questionnaire = await db.Questionnaires.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == questionnaireId, cancellationToken);

        if (questionnaire is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var questions = await db.QuestionnaireQuestions.AsNoTracking()
            .Where(question => question.QuestionnaireId == questionnaireId)
            .OrderBy(question => question.OrderNo)
            .ToListAsync(cancellationToken);

        var conditionIds = questions.Select(question => question.Id).ToList();
        var conditions = await db.QuestionnaireConditions.AsNoTracking()
            .Where(condition => conditionIds.Contains(condition.QuestionId))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return View(questionnaire, questions, conditions);
    }

    public async Task<QuestionnaireView> CreateAsync(QuestionnaireCommand command, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        if (command.JobTemplateId is { } templateId)
        {
            var exists = await db.JobTemplates.AsNoTracking()
                .AnyAsync(template => template.Id == templateId, cancellationToken);

            if (!exists)
            {
                throw new DomainException(ErrorCodes.NotFound, "The job template does not exist.", field: "jobTemplateId");
            }
        }

        await DeactivateActivesAsync(command.Scope, command.JobTemplateId, cancellationToken);

        var questionnaire = new Questionnaire
        {
            TenantId = tenantId,
            Scope = command.Scope,
            JobTemplateId = command.JobTemplateId,
            Name = command.Name,
            Version = 1,
            Active = true,
        };

        db.Questionnaires.Add(questionnaire);
        var (questions, conditions) = WriteQuestions(questionnaire.Id, command.Questions);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return View(questionnaire, questions, conditions);
    }

    public async Task<QuestionnaireView> ReplaceAsync(
        Guid questionnaireId, QuestionnaireCommand command, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var current = await db.Questionnaires
            .SingleOrDefaultAsync(candidate => candidate.Id == questionnaireId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The questionnaire does not exist.");

        if (current.Scope != command.Scope || current.JobTemplateId != command.JobTemplateId)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The scope and the template of a questionnaire do not change; create another one.",
                field: "scope");
        }

        var inUse = await db.VacancyQuestionnaires.AsNoTracking()
            .AnyAsync(link => link.QuestionnaireId == questionnaireId, cancellationToken);

        if (inUse)
        {
            // SCR-08. The version that was answered stays exactly as it was.
            await DeactivateActivesAsync(current.Scope, current.JobTemplateId, cancellationToken);

            var next = new Questionnaire
            {
                TenantId = tenantId,
                Scope = current.Scope,
                JobTemplateId = current.JobTemplateId,
                Name = command.Name,
                Version = current.Version + 1,
                Active = true,
            };

            db.Questionnaires.Add(next);
            var (questions, conditions) = WriteQuestions(next.Id, command.Questions);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return View(next, questions, conditions);
        }

        current.Name = command.Name;

        var existingQuestions = await db.QuestionnaireQuestions
            .Where(question => question.QuestionnaireId == questionnaireId)
            .Select(question => question.Id)
            .ToListAsync(cancellationToken);

        // A condition may point at a parent in the same set, so it is deleted first; the cascade
        // on question_id alone cannot order the two deletes.
        await db.QuestionnaireConditions
            .Where(condition => existingQuestions.Contains(condition.QuestionId) || existingQuestions.Contains(condition.DependsOnQuestionId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.QuestionnaireQuestions
            .Where(question => question.QuestionnaireId == questionnaireId)
            .ExecuteDeleteAsync(cancellationToken);

        var (updatedQuestions, updatedConditions) = WriteQuestions(questionnaireId, command.Questions);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return View(current, updatedQuestions, updatedConditions);
    }

    private async Task DeactivateActivesAsync(
        QuestionnaireScope scope, Guid? jobTemplateId, CancellationToken cancellationToken)
    {
        var actives = db.Questionnaires.Where(questionnaire => questionnaire.Active && questionnaire.Scope == scope);

        actives = scope == QuestionnaireScope.General
            ? actives.Where(questionnaire => questionnaire.JobTemplateId == null)
            : actives.Where(questionnaire => questionnaire.JobTemplateId == jobTemplateId);

        await actives.ExecuteUpdateAsync(
            update => update.SetProperty(questionnaire => questionnaire.Active, false), cancellationToken);
    }

    private (List<QuestionnaireQuestion> Questions, List<QuestionnaireCondition> Conditions) WriteQuestions(
        Guid questionnaireId, IReadOnlyList<QuestionCommand> commands)
    {
        var tenantId = TenantId();
        var byCode = new Dictionary<string, QuestionnaireQuestion>(StringComparer.Ordinal);
        var questions = new List<QuestionnaireQuestion>();

        foreach (var command in commands)
        {
            var question = new QuestionnaireQuestion
            {
                TenantId = tenantId,
                QuestionnaireId = questionnaireId,
                Code = command.Code,
                OrderNo = command.OrderNo,
                Kind = command.Kind,
                Prompt = command.Prompt,
                Help = command.Help,
                Required = command.Required,
                Knockout = command.Knockout,
                RedFlag = command.RedFlag,
                Options = command.Options,
                ExpectedValue = command.ExpectedValue,
            };

            byCode[command.Code] = question;
            questions.Add(question);
        }

        db.QuestionnaireQuestions.AddRange(questions);

        var conditions = new List<QuestionnaireCondition>();

        foreach (var command in commands)
        {
            if (command.Condition is not { } condition)
            {
                continue;
            }

            conditions.Add(new QuestionnaireCondition
            {
                TenantId = tenantId,
                QuestionId = byCode[command.Code].Id,
                DependsOnQuestionId = byCode[condition.DependsOnCode].Id,
                Operator = condition.Operator,
                Value = condition.Value,
            });
        }

        db.QuestionnaireConditions.AddRange(conditions);
        return (questions, conditions);
    }

    internal static QuestionnaireView View(
        Questionnaire questionnaire,
        IReadOnlyList<QuestionnaireQuestion> questions,
        IReadOnlyList<QuestionnaireCondition> conditions)
    {
        var codeById = questions.ToDictionary(question => question.Id, question => question.Code);
        var conditionByQuestion = conditions.ToDictionary(condition => condition.QuestionId);

        return new QuestionnaireView(
            questionnaire.Id,
            QuestionnaireWords.ToDatabase(questionnaire.Scope),
            questionnaire.JobTemplateId,
            questionnaire.Name,
            questionnaire.Version,
            questionnaire.Active,
            questionnaire.CreatedAt,
            questions
                .OrderBy(question => question.OrderNo)
                .Select(question => new QuestionnaireQuestionView(
                    question.Id,
                    question.Code,
                    question.OrderNo,
                    QuestionnaireWords.ToDatabase(question.Kind),
                    question.Prompt,
                    question.Help,
                    question.Required,
                    question.Knockout,
                    question.RedFlag,
                    question.Options.ToJsonString(),
                    question.ExpectedValue?.ToJsonString(),
                    conditionByQuestion.TryGetValue(question.Id, out var condition)
                        ? new QuestionnaireConditionView(
                            condition.DependsOnQuestionId,
                            codeById.GetValueOrDefault(condition.DependsOnQuestionId, string.Empty),
                            QuestionnaireWords.ToDatabase(condition.Operator),
                            condition.Value?.ToJsonString())
                        : null))
                .ToList());
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A questionnaire lives inside a tenant; none is bound.");
}
