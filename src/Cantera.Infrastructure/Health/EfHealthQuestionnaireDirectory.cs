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
                Array.Empty<HealthQuestionView>()))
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
                    .ToList())).ToList());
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
