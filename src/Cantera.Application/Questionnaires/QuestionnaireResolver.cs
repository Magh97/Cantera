using System.Text.Json.Nodes;
using Cantera.Domain.Common;
using Cantera.Domain.Questionnaires;

namespace Cantera.Application.Questionnaires;

/// <summary>
/// SCR-03 and SCR-05. One question of the merged list, with the scope and version that owns it and
/// whether its condition holds for the answers at hand. Hidden questions travel with Visible=false so
/// the client can tell "not shown yet" from "does not exist".
/// </summary>
public sealed record ResolvedQuestion(
    Guid Id,
    string Code,
    string Scope,
    Guid QuestionnaireId,
    int QuestionnaireVersion,
    short OrderNo,
    string Kind,
    string Prompt,
    string? Help,
    bool Required,
    bool Knockout,
    bool RedFlag,
    string Options,
    string? ExpectedValue,
    bool Visible,
    QuestionnaireConditionView? Condition);

public sealed record ResolvedQuestionnaire(IReadOnlyList<ResolvedQuestion> Questions);

/// <summary>
/// SCR-03. Evaluates the seven operators and resolves visibility through the tree: a question whose
/// parent is unanswered or hidden is hidden, even when its own condition would otherwise hold. The
/// same questionnaire version with different answers is the whole mechanism of the dependent form.
/// </summary>
public static class QuestionnaireResolver
{
    public static ResolvedQuestionnaire Resolve(
        QuestionnaireView? general,
        QuestionnaireView? job,
        IReadOnlyDictionary<string, JsonNode?> answers)
    {
        var ordered = new List<(QuestionnaireView Owner, QuestionnaireQuestionView Question)>();

        if (general is not null)
        {
            ordered.AddRange(general.Questions.Select(question => (general, question)));
        }

        if (job is not null)
        {
            ordered.AddRange(job.Questions.Select(question => (job, question)));
        }

        var byCode = new Dictionary<string, (QuestionnaireView Owner, QuestionnaireQuestionView Question)>(StringComparer.Ordinal);

        foreach (var item in ordered)
        {
            if (!byCode.TryAdd(item.Question.Code, item))
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    $"The code '{item.Question.Code}' appears in both questionnaires; one code, one question.",
                    field: "questionnaires");
            }
        }

        var memo = new Dictionary<string, bool>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);

        bool Visible(string code)
        {
            if (memo.TryGetValue(code, out var known))
            {
                return known;
            }

            if (!visiting.Add(code))
            {
                return false;
            }

            var (_, question) = byCode[code];
            var visible = question.Condition is not { } condition
                || (byCode.ContainsKey(condition.DependsOnCode)
                    && Visible(condition.DependsOnCode)
                    && answers.TryGetValue(condition.DependsOnCode, out var parentAnswer)
                    && parentAnswer is not null
                    && Holds(condition, parentAnswer));

            visiting.Remove(code);
            memo[code] = visible;
            return visible;
        }

        var resolved = ordered
            .OrderBy(item => item.Owner.Scope == "general" ? 0 : 1)
            .ThenBy(item => item.Question.OrderNo)
            .Select(item => new ResolvedQuestion(
                item.Question.Id,
                item.Question.Code,
                item.Owner.Scope == "general" ? "general" : "job",
                item.Owner.Id,
                item.Owner.Version,
                item.Question.OrderNo,
                item.Question.Kind,
                item.Question.Prompt,
                item.Question.Help,
                item.Question.Required,
                item.Question.Knockout,
                item.Question.RedFlag,
                item.Question.Options,
                item.Question.ExpectedValue,
                Visible(item.Question.Code),
                item.Question.Condition))
            .ToList();

        return new ResolvedQuestionnaire(resolved);
    }

    private static bool Holds(QuestionnaireConditionView condition, JsonNode answer)
    {
        var value = Parse(condition.Value);

        return condition.Operator switch
        {
            "equals" => value is not null && JsonNode.DeepEquals(answer, value),
            "not_equals" => value is not null && !JsonNode.DeepEquals(answer, value),
            "in" => value is JsonArray set && set.Any(candidate => JsonNode.DeepEquals(answer, candidate)),
            "is_true" => answer.GetValueKind() == System.Text.Json.JsonValueKind.True,
            "is_false" => answer.GetValueKind() == System.Text.Json.JsonValueKind.False,
            "greater_than" => Compare(answer, value) is { } greater && greater > 0,
            "less_than" => Compare(answer, value) is { } less && less < 0,
            _ => false,
        };
    }

    private static JsonNode? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(value);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static int? Compare(JsonNode answer, JsonNode? value)
    {
        if (value is null)
        {
            return null;
        }

        if (answer.GetValueKind() == System.Text.Json.JsonValueKind.String
            && value.GetValueKind() == System.Text.Json.JsonValueKind.String)
        {
            if (DateTimeOffset.TryParse(answer.GetValue<string>(), out var left)
                && DateTimeOffset.TryParse(value.GetValue<string>(), out var right))
            {
                return left.CompareTo(right);
            }
        }

        try
        {
            if (decimal.TryParse(answer.ToJsonString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var left)
                && decimal.TryParse(value.ToJsonString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var right))
            {
                return left.CompareTo(right);
            }
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        return null;
    }
}
