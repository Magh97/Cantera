using System.Text.Json.Nodes;
using Cantera.Domain.Common;
using Cantera.Domain.Questionnaires;

namespace Cantera.Application.Questionnaires;

/// <summary>One question of a questionnaire, with its condition expressed by the parent's code.</summary>
public sealed record QuestionnaireQuestionDraft(
    string? Code,
    short OrderNo,
    string? Kind,
    string? Prompt,
    string? Help,
    bool Required,
    bool Knockout,
    bool RedFlag,
    IReadOnlyList<string>? Options,
    JsonNode? ExpectedValue,
    QuestionnaireConditionDraft? Condition);

/// <summary>A condition refers to its parent by code so a whole questionnaire can be saved in one call.</summary>
public sealed record QuestionnaireConditionDraft(string? DependsOnCode, string? Operator, JsonNode? Value);

/// <summary>The whole definition the editor saves: the name and the ordered set of questions.</summary>
public sealed record QuestionnaireDraft(
    string? Name,
    string? Scope,
    Guid? JobTemplateId,
    IReadOnlyList<QuestionnaireQuestionDraft>? Questions);

public sealed record QuestionnaireConditionView(Guid DependsOnQuestionId, string DependsOnCode, string Operator, string? Value);

public sealed record QuestionnaireQuestionView(
    Guid Id,
    string Code,
    short OrderNo,
    string Kind,
    string Prompt,
    string? Help,
    bool Required,
    bool Knockout,
    bool RedFlag,
    string Options,
    string? ExpectedValue,
    QuestionnaireConditionView? Condition);

public sealed record QuestionnaireView(
    Guid Id,
    string Scope,
    Guid? JobTemplateId,
    string Name,
    int Version,
    bool Active,
    DateTimeOffset CreatedAt,
    IReadOnlyList<QuestionnaireQuestionView> Questions);

public sealed record QuestionnaireListItem(
    Guid Id,
    string Scope,
    Guid? JobTemplateId,
    string Name,
    int Version,
    bool Active,
    int QuestionCount,
    int ConditionCount,
    bool InUse);

/// <summary>The normalized command the directory writes.</summary>
public sealed record QuestionnaireCommand(
    string Name,
    QuestionnaireScope Scope,
    Guid? JobTemplateId,
    IReadOnlyList<QuestionCommand> Questions);

public sealed record QuestionCommand(
    string Code,
    short OrderNo,
    QuestionKind Kind,
    string Prompt,
    string? Help,
    bool Required,
    bool Knockout,
    bool RedFlag,
    JsonArray Options,
    JsonNode? ExpectedValue,
    ConditionCommand? Condition);

public sealed record ConditionCommand(string DependsOnCode, ConditionOperator Operator, JsonNode? Value);

public interface IQuestionnaireDirectory
{
    Task<IReadOnlyList<QuestionnaireListItem>> ListAsync(
        QuestionnaireScope? scope, Guid? jobTemplateId, CancellationToken cancellationToken);

    Task<QuestionnaireView?> GetAsync(Guid questionnaireId, CancellationToken cancellationToken);

    Task<QuestionnaireView> CreateAsync(QuestionnaireCommand command, CancellationToken cancellationToken);

    Task<QuestionnaireView> ReplaceAsync(
        Guid questionnaireId, QuestionnaireCommand command, CancellationToken cancellationToken);
}

/// <summary>
/// SCR-01, SCR-02 and SCR-08. Reads and writes the questionnaire definition. A questionnaire that is
/// already in use is never rewritten: the directory creates the next version and leaves the old one
/// for the applications that answered it. Validation of the tree lives here, before the database
/// sees half of it.
/// </summary>
public sealed class QuestionnaireHandlers(IQuestionnaireDirectory questionnaires)
{
    private static readonly Dictionary<string, QuestionKind> Kinds = new(StringComparer.Ordinal)
    {
        ["yes_no"] = QuestionKind.YesNo,
        ["single_choice"] = QuestionKind.SingleChoice,
        ["multi_choice"] = QuestionKind.MultiChoice,
        ["number"] = QuestionKind.Number,
        ["date"] = QuestionKind.Date,
        ["text"] = QuestionKind.Text,
    };

    private static readonly Dictionary<string, ConditionOperator> Operators = new(StringComparer.Ordinal)
    {
        ["equals"] = ConditionOperator.Equals,
        ["not_equals"] = ConditionOperator.NotEquals,
        ["in"] = ConditionOperator.In,
        ["is_true"] = ConditionOperator.IsTrue,
        ["is_false"] = ConditionOperator.IsFalse,
        ["greater_than"] = ConditionOperator.GreaterThan,
        ["less_than"] = ConditionOperator.LessThan,
    };

    public Task<IReadOnlyList<QuestionnaireListItem>> ListAsync(
        string? scope, Guid? jobTemplateId, CancellationToken cancellationToken)
    {
        QuestionnaireScope? parsed = null;

        if (!string.IsNullOrWhiteSpace(scope))
        {
            parsed = scope == "general" ? QuestionnaireScope.General
                : scope == "job" ? QuestionnaireScope.Job
                : throw new DomainException(
                    ErrorCodes.ValidationFailed, "The scope is 'general' or 'job'.", field: "scope");
        }

        return questionnaires.ListAsync(parsed, jobTemplateId, cancellationToken);
    }

    public async Task<QuestionnaireView> GetAsync(Guid questionnaireId, CancellationToken cancellationToken) =>
        await questionnaires.GetAsync(questionnaireId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The questionnaire does not exist.");

    public Task<QuestionnaireView> CreateAsync(QuestionnaireDraft draft, CancellationToken cancellationToken) =>
        questionnaires.CreateAsync(Normalize(draft), cancellationToken);

    public Task<QuestionnaireView> ReplaceAsync(
        Guid questionnaireId, QuestionnaireDraft draft, CancellationToken cancellationToken) =>
        questionnaires.ReplaceAsync(questionnaireId, Normalize(draft), cancellationToken);

    /// <summary>Parses and checks the whole tree: codes, orders, kinds, operators and a cycle-free graph.</summary>
    private static QuestionnaireCommand Normalize(QuestionnaireDraft draft)
    {
        var name = (draft.Name ?? string.Empty).Trim();

        if (name.Length == 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The questionnaire needs a name.", field: "name");
        }

        var scope = draft.Scope switch
        {
            "general" => QuestionnaireScope.General,
            "job" => QuestionnaireScope.Job,
            _ => throw new DomainException(
                ErrorCodes.ValidationFailed, "The scope is 'general' or 'job'.", field: "scope"),
        };

        if (scope == QuestionnaireScope.Job && draft.JobTemplateId is null)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "A job questionnaire references one job template.", field: "jobTemplateId");
        }

        if (scope == QuestionnaireScope.General && draft.JobTemplateId is not null)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "A general questionnaire does not reference a template.", field: "jobTemplateId");
        }

        var source = draft.Questions ?? [];
        var codes = new HashSet<string>(StringComparer.Ordinal);
        var orders = new HashSet<short>();

        var basics = new List<(QuestionnaireQuestionDraft Draft, string Code, QuestionKind Kind)>();

        foreach (var question in source)
        {
            var code = (question.Code ?? string.Empty).Trim();

            if (code.Length is < 1 or > 40 || !code.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "A question code is 1 to 40 letters, digits or underscores.",
                    field: "questions");
            }

            if (!codes.Add(code))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    $"The code '{code}' appears twice in the questionnaire.",
                    field: "questions");
            }

            if (question.OrderNo < 1 || !orders.Add(question.OrderNo))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "Each question needs a positive order that no other question uses.",
                    field: "questions");
            }

            if (string.IsNullOrWhiteSpace(question.Prompt))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed, $"Question '{code}' needs a prompt.", field: "questions");
            }

            if (!Kinds.TryGetValue(question.Kind ?? string.Empty, out var kind))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    $"Question '{code}' has a kind that is not yes_no, single_choice, multi_choice, number, date or text.",
                    field: "questions");
            }

            if (kind is QuestionKind.SingleChoice or QuestionKind.MultiChoice && (question.Options?.Count ?? 0) < 1)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    $"Question '{code}' is a choice and needs at least one option.",
                    field: "questions");
            }

            basics.Add((question, code, kind));
        }

        var commands = new List<QuestionCommand>(basics.Count);

        foreach (var (question, code, kind) in basics)
        {
            ConditionCommand? condition = null;

            if (question.Condition is { } raw)
            {
                var dependsOn = (raw.DependsOnCode ?? string.Empty).Trim();

                if (!codes.Contains(dependsOn))
                {
                    throw new DomainException(
                        ErrorCodes.QuestionConditionInvalid,
                        $"Question '{code}' depends on '{dependsOn}', which is not in this questionnaire.",
                        field: "questions");
                }

                if (dependsOn == code)
                {
                    throw new DomainException(
                        ErrorCodes.QuestionConditionInvalid,
                        $"Question '{code}' cannot depend on itself.",
                        field: "questions");
                }

                if (!Operators.TryGetValue(raw.Operator ?? string.Empty, out var op))
                {
                    throw new DomainException(
                        ErrorCodes.QuestionConditionInvalid,
                        "The condition operator is not one of the seven the contract declares.",
                        field: "questions");
                }

                var needsValue = op is not (ConditionOperator.IsTrue or ConditionOperator.IsFalse);

                if (needsValue && raw.Value is null)
                {
                    throw new DomainException(
                        ErrorCodes.QuestionConditionInvalid,
                        $"Question '{code}' has a condition that needs a value.",
                        field: "questions");
                }

                condition = new ConditionCommand(dependsOn, op, needsValue ? raw.Value : null);
            }

            var options = new JsonArray();
            foreach (var option in question.Options ?? [])
            {
                options.Add(option);
            }

            commands.Add(new QuestionCommand(
                code,
                question.OrderNo,
                kind,
                question.Prompt!.Trim(),
                string.IsNullOrWhiteSpace(question.Help) ? null : question.Help.Trim(),
                question.Required,
                question.Knockout,
                question.RedFlag,
                options,
                question.ExpectedValue,
                condition));
        }

        EnsureAcyclic(commands);

        return new QuestionnaireCommand(name, scope, draft.JobTemplateId, commands.OrderBy(question => question.OrderNo).ToList());
    }

    /// <summary>A question that waits, directly or through others, for itself would never be shown.</summary>
    private static void EnsureAcyclic(IReadOnlyCollection<QuestionCommand> questions)
    {
        var parents = questions
            .Where(question => question.Condition is not null)
            .ToDictionary(question => question.Code, question => question.Condition!.DependsOnCode, StringComparer.Ordinal);

        foreach (var start in parents.Keys)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var current = start;

            while (parents.TryGetValue(current, out var parent))
            {
                if (!seen.Add(current))
                {
                    throw new DomainException(
                        ErrorCodes.QuestionConditionInvalid,
                        $"The condition around '{start}' forms a cycle and would never be shown.",
                        field: "questions");
                }

                current = parent;
            }
        }
    }
}
