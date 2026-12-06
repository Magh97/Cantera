using Cantera.Application.Abstractions;
using Cantera.Application.Health;
using Cantera.Domain.Common;
using Cantera.Domain.Health;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Health;

/// <summary>
/// V2-030. The editor reads and writes one draft. A published version is immutable here: every
/// write checks the status first, and the unique indexes back the checks the application makes.
/// </summary>
public sealed class EfHealthQuestionnaireDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IClock clock) : IHealthQuestionnaireDirectory
{
    public async Task<IReadOnlyList<HealthQuestionnaireView>> ListAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rows = await db.HealthQuestionnaires.AsNoTracking()
            .OrderByDescending(row => row.Version)
            .Select(row => new HealthQuestionnaireView(
                row.Id,
                row.Version,
                HealthWords.Questionnaire(row.Status),
                row.PublishedAt,
                Array.Empty<HealthQuestionView>(),
                Array.Empty<HealthConditionView>()))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return rows;
    }

    public async Task<HealthQuestionnaireView> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);
        var view = await ReadAsync(id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    public async Task<HealthQuestionnaireView> CreateDraftAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var version = (await db.HealthQuestionnaires
            .MaxAsync(row => (int?)row.Version, cancellationToken) ?? 0) + 1;

        var questionnaire = new HealthQuestionnaire
        {
            TenantId = TenantId(),
            Version = version,
            Status = HealthQuestionnaireStatus.Draft,
            CreatedAt = clock.UtcNow,
        };

        db.HealthQuestionnaires.Add(questionnaire);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "health_questionnaire",
            entityId: questionnaire.Id,
            action: "create",
            before: null,
            after: new { version, status = "draft" },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(questionnaire.Id, cancellationToken);
    }

    public async Task<HealthQuestionnaireView> PublishAsync(
        Guid id, Guid actorId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var questionnaire = await db.HealthQuestionnaires
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The questionnaire does not exist.");

        if (questionnaire.Status != HealthQuestionnaireStatus.Draft)
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "Only a draft can be published.",
                field: "status");
        }

        var hasQuestion = await db.HealthQuestions
            .AnyAsync(row => row.QuestionnaireId == id && row.Active, cancellationToken);

        if (!hasQuestion)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A questionnaire needs at least one active question before it is published.",
                field: "questions");
        }

        var published = await db.HealthQuestionnaires
            .SingleOrDefaultAsync(row => row.Status == HealthQuestionnaireStatus.Published, cancellationToken);

        if (published is not null && published.Id != id)
        {
            published.Status = HealthQuestionnaireStatus.Retired;
            await db.SaveChangesAsync(cancellationToken);
        }

        questionnaire.Status = HealthQuestionnaireStatus.Published;
        questionnaire.PublishedAt = clock.UtcNow;
        questionnaire.PublishedBy = actorId;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "health_questionnaire",
            entityId: id,
            action: "publish",
            before: new { status = "draft" },
            after: new { status = "published", version = questionnaire.Version },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<HealthQuestionnaireView> RetireAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var questionnaire = await db.HealthQuestionnaires
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The questionnaire does not exist.");

        if (questionnaire.Status != HealthQuestionnaireStatus.Published)
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "Only the published version can be retired.",
                field: "status");
        }

        questionnaire.Status = HealthQuestionnaireStatus.Retired;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "health_questionnaire",
            entityId: id,
            action: "retire",
            before: new { status = "published" },
            after: new { status = "retired" },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<HealthQuestionnaireView> AddQuestionAsync(
        Guid questionnaireId, HealthQuestionCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var questionnaire = await RequireDraftAsync(questionnaireId, cancellationToken);
        var text = (command.Text ?? string.Empty).Trim();

        if (text.Length == 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The question needs its text.", field: "text");
        }

        var position = command.Position
            ?? (short)((await db.HealthQuestions.Where(row => row.QuestionnaireId == questionnaireId)
                .MaxAsync(row => (short?)row.Position, cancellationToken) ?? 0) + 1);

        var key = string.IsNullOrWhiteSpace(command.Key) ? $"q{position}" : command.Key.Trim();

        var question = new HealthQuestion
        {
            TenantId = TenantId(),
            QuestionnaireId = questionnaire.Id,
            Key = key,
            Text = text,
            HelpText = string.IsNullOrWhiteSpace(command.HelpText) ? null : command.HelpText.Trim(),
            Kind = ParseKind(command.Kind),
            Position = position,
            Required = command.Required ?? false,
            Active = command.Active ?? true,
            CreatedAt = clock.UtcNow,
        };

        db.HealthQuestions.Add(question);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That question key already exists in the version.",
                field: "key");
        }

        await audit.WriteAsync(
            entity: "health_question",
            entityId: question.Id,
            action: "create",
            before: null,
            after: new { questionnaireId, key, position },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(questionnaireId, cancellationToken);
    }

    public async Task<HealthQuestionnaireView> UpdateQuestionAsync(
        Guid questionId, HealthQuestionCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var question = await db.HealthQuestions
            .SingleOrDefaultAsync(row => row.Id == questionId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The question does not exist.");

        await RequireDraftAsync(question.QuestionnaireId, cancellationToken);

        if (command.Text is not null)
        {
            var text = command.Text.Trim();

            if (text.Length == 0)
            {
                throw new DomainException(ErrorCodes.ValidationFailed, "The question needs its text.", field: "text");
            }

            question.Text = text;
        }

        if (command.HelpText is not null)
        {
            question.HelpText = string.IsNullOrWhiteSpace(command.HelpText) ? null : command.HelpText.Trim();
        }

        if (command.Kind is not null)
        {
            question.Kind = ParseKind(command.Kind);
        }

        if (command.Position is { } position)
        {
            question.Position = position;
        }

        if (command.Required is { } required)
        {
            question.Required = required;
        }

        if (command.Active is { } active)
        {
            question.Active = active;
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "health_question",
            entityId: question.Id,
            action: "update",
            before: null,
            after: new { text = question.Text, position = question.Position, active = question.Active },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(question.QuestionnaireId, cancellationToken);
    }

    public async Task<HealthQuestionnaireView> AddOptionAsync(
        Guid questionId, HealthOptionCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var question = await db.HealthQuestions
            .SingleOrDefaultAsync(row => row.Id == questionId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The question does not exist.");

        await RequireDraftAsync(question.QuestionnaireId, cancellationToken);
        var label = (command.Label ?? string.Empty).Trim();

        if (label.Length == 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The option needs its label.", field: "label");
        }

        var position = command.Position
            ?? (short)((await db.HealthOptions.Where(row => row.QuestionId == questionId)
                .MaxAsync(row => (short?)row.Position, cancellationToken) ?? 0) + 1);
        var key = string.IsNullOrWhiteSpace(command.Key) ? $"o{position}" : command.Key.Trim();

        var option = new HealthOption
        {
            TenantId = TenantId(),
            QuestionId = questionId,
            Key = key,
            Label = label,
            Position = position,
            Active = command.Active ?? true,
        };

        db.HealthOptions.Add(option);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That option key already exists in the question.",
                field: "key");
        }

        await audit.WriteAsync(
            entity: "health_option",
            entityId: option.Id,
            action: "create",
            before: null,
            after: new { questionId, key, position },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(question.QuestionnaireId, cancellationToken);
    }

    public async Task<HealthQuestionnaireView> UpdateOptionAsync(
        Guid optionId, HealthOptionCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var option = await db.HealthOptions
            .SingleOrDefaultAsync(row => row.Id == optionId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The option does not exist.");

        var question = await db.HealthQuestions
            .SingleAsync(row => row.Id == option.QuestionId, cancellationToken);

        await RequireDraftAsync(question.QuestionnaireId, cancellationToken);

        if (command.Label is not null)
        {
            var label = command.Label.Trim();

            if (label.Length == 0)
            {
                throw new DomainException(ErrorCodes.ValidationFailed, "The option needs its label.", field: "label");
            }

            option.Label = label;
        }

        if (command.Position is { } position)
        {
            option.Position = position;
        }

        if (command.Active is { } active)
        {
            option.Active = active;
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "health_option",
            entityId: option.Id,
            action: "update",
            before: null,
            after: new { label = option.Label, position = option.Position, active = option.Active },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(question.QuestionnaireId, cancellationToken);
    }

    private async Task<HealthQuestionnaire> RequireDraftAsync(
        Guid questionnaireId, CancellationToken cancellationToken)
    {
        var questionnaire = await db.HealthQuestionnaires
            .SingleOrDefaultAsync(row => row.Id == questionnaireId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The questionnaire does not exist.");

        if (questionnaire.Status != HealthQuestionnaireStatus.Draft)
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "A published version is read-only; create the next draft.",
                field: "status");
        }

        return questionnaire;
    }

    public async Task<HealthQuestionnaireView> AddConditionAsync(
        Guid questionId, HealthConditionCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var question = await db.HealthQuestions
            .SingleOrDefaultAsync(row => row.Id == questionId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The question does not exist.");

        await RequireDraftAsync(question.QuestionnaireId, cancellationToken);

        if (command.ParentQuestionId is not { } parentQuestionId
            || command.ParentOptionId is not { } parentOptionId)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A condition names its parent question and option.",
                field: "parentOptionId");
        }

        if (parentQuestionId == questionId)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A question cannot depend on itself.",
                field: "parentQuestionId");
        }

        var parent = await db.HealthQuestions.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == parentQuestionId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The parent question does not exist.", field: "parentQuestionId");

        if (parent.QuestionnaireId != question.QuestionnaireId)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The parent question belongs to another version.",
                field: "parentQuestionId");
        }

        var optionBelongs = await db.HealthOptions.AsNoTracking()
            .AnyAsync(option => option.Id == parentOptionId && option.QuestionId == parentQuestionId, cancellationToken);

        if (!optionBelongs)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The parent option does not belong to the parent question.",
                field: "parentOptionId");
        }

        if (await ReachesAsync(questionId, parentQuestionId, cancellationToken))
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "That condition would create a cycle.",
                field: "parentQuestionId");
        }

        var condition = new HealthCondition
        {
            TenantId = TenantId(),
            QuestionId = questionId,
            ParentQuestionId = parentQuestionId,
            ParentOptionId = parentOptionId,
            Effect = ParseEffect(command.Effect),
            CreatedAt = clock.UtcNow,
        };

        db.HealthConditions.Add(condition);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That parent option already conditions the question.",
                field: "parentOptionId");
        }

        await audit.WriteAsync(
            entity: "health_condition",
            entityId: condition.Id,
            action: "create",
            before: null,
            after: new { questionId, parentQuestionId, parentOptionId, effect = HealthWords.Condition(condition.Effect) },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(question.QuestionnaireId, cancellationToken);
    }

    public async Task<HealthQuestionnaireView> RemoveConditionAsync(
        Guid conditionId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var condition = await db.HealthConditions
            .SingleOrDefaultAsync(row => row.Id == conditionId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The condition does not exist.");

        var question = await db.HealthQuestions
            .SingleAsync(row => row.Id == condition.QuestionId, cancellationToken);

        await RequireDraftAsync(question.QuestionnaireId, cancellationToken);
        db.HealthConditions.Remove(condition);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "health_condition",
            entityId: conditionId,
            action: "delete",
            before: new { condition.QuestionId, condition.ParentQuestionId, condition.ParentOptionId },
            after: null,
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(question.QuestionnaireId, cancellationToken);
    }

    public async Task<HealthResolution> ResolveAsync(
        Guid questionnaireId,
        IReadOnlyList<HealthAnswerInput> answers,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var questions = await db.HealthQuestions.AsNoTracking()
            .Where(row => row.QuestionnaireId == questionnaireId && row.Active)
            .OrderBy(row => row.Position)
            .ToListAsync(cancellationToken);

        var questionIds = questions.Select(question => question.Id).ToList();

        var conditions = await db.HealthConditions.AsNoTracking()
            .Where(row => questionIds.Contains(row.QuestionId))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var answerByQuestion = answers
            .GroupBy(answer => answer.QuestionId)
            .ToDictionary(group => group.Key, group => group.Last());

        var conditionsByQuestion = conditions
            .GroupBy(condition => condition.QuestionId)
            .ToDictionary(group => group.Key, group => group.ToList());

        var states = new List<HealthQuestionState>(questions.Count);

        foreach (var question in questions)
        {
            var visible = true;
            var required = question.Required;

            if (conditionsByQuestion.TryGetValue(question.Id, out var matches))
            {
                visible = false;
                required = question.Required;

                foreach (var condition in matches)
                {
                    if (answerByQuestion.TryGetValue(condition.ParentQuestionId, out var parentAnswer)
                        && parentAnswer.OptionId == condition.ParentOptionId)
                    {
                        visible = true;
                        required = required || condition.Effect == HealthConditionEffect.Required;
                    }
                }
            }

            if (!visible)
            {
                required = false;
            }

            var answered = answerByQuestion.TryGetValue(question.Id, out var answer) && IsAnswered(answer);
            states.Add(new HealthQuestionState(question.Id, visible, required, answered));
        }

        var missing = states
            .Where(state => state.Visible && state.Required && !state.Answered)
            .Select(state => state.QuestionId)
            .ToList();

        return new HealthResolution(states, missing);
    }

    private static bool IsAnswered(HealthAnswerInput answer) =>
        answer.OptionId is not null
        || !string.IsNullOrWhiteSpace(answer.TextValue)
        || answer.NumberValue is not null
        || answer.BooleanValue is not null;

    private async Task<bool> ReachesAsync(
        Guid from, Guid target, CancellationToken cancellationToken)
    {
        var conditions = await db.HealthConditions.AsNoTracking()
            .Select(row => new { row.ParentQuestionId, row.QuestionId })
            .ToListAsync(cancellationToken);

        var children = conditions
            .GroupBy(row => row.ParentQuestionId)
            .ToDictionary(group => group.Key, group => group.Select(row => row.QuestionId).ToList());

        var pending = new Stack<Guid>();
        var seen = new HashSet<Guid>();
        pending.Push(from);

        while (pending.Count > 0)
        {
            var current = pending.Pop();

            if (current == target)
            {
                return true;
            }

            if (!seen.Add(current) || !children.TryGetValue(current, out var next))
            {
                continue;
            }

            foreach (var child in next)
            {
                pending.Push(child);
            }
        }

        return false;
    }

    private static HealthConditionEffect ParseEffect(string? effect) => (effect ?? "visible").Trim() switch
    {
        "visible" => HealthConditionEffect.Visible,
        "required" => HealthConditionEffect.Required,
        _ => throw new DomainException(
            ErrorCodes.ValidationFailed,
            "The condition effect is visible or required.",
            field: "effect"),
    };

    private async Task<HealthQuestionnaireView> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        var questionnaire = await db.HealthQuestionnaires.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The questionnaire does not exist.");

        var questions = await db.HealthQuestions.AsNoTracking()
            .Where(row => row.QuestionnaireId == id)
            .OrderBy(row => row.Position)
            .ThenBy(row => row.Key)
            .ToListAsync(cancellationToken);

        var questionIds = questions.Select(row => row.Id).ToList();

        var options = await db.HealthOptions.AsNoTracking()
            .Where(row => questionIds.Contains(row.QuestionId))
            .OrderBy(row => row.Position)
            .ToListAsync(cancellationToken);

        var optionRows = options
            .GroupBy(row => row.QuestionId)
            .ToDictionary(group => group.Key, group => group.ToList());

        var conditions = await db.HealthConditions.AsNoTracking()
            .Where(condition => questionIds.Contains(condition.QuestionId))
            .ToListAsync(cancellationToken);

        return new HealthQuestionnaireView(
            questionnaire.Id,
            questionnaire.Version,
            HealthWords.Questionnaire(questionnaire.Status),
            questionnaire.PublishedAt,
            questions.Select(question => new HealthQuestionView(
                question.Id,
                question.Key,
                question.Text,
                question.HelpText,
                HealthWords.Question(question.Kind),
                question.Position,
                question.Required,
                question.Active,
                optionRows.GetValueOrDefault(question.Id, [])
                    .Select(option => new HealthOptionView(
                        option.Id, option.Key, option.Label, option.Position, option.Active))
                    .ToList())).ToList(),
            conditions.Select(condition => new HealthConditionView(
                condition.Id,
                condition.QuestionId,
                condition.ParentQuestionId,
                condition.ParentOptionId,
                HealthWords.Condition(condition.Effect))).ToList());
    }

    private static HealthQuestionKind ParseKind(string? kind) => (kind ?? "text").Trim() switch
    {
        "text" => HealthQuestionKind.Text,
        "single_choice" => HealthQuestionKind.SingleChoice,
        "boolean" => HealthQuestionKind.Boolean,
        "number" => HealthQuestionKind.Number,
        _ => throw new DomainException(
            ErrorCodes.ValidationFailed,
            "The question kind is text, single_choice, boolean or number.",
            field: "kind"),
    };

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A health questionnaire is edited inside a tenant; none is bound.");
}
