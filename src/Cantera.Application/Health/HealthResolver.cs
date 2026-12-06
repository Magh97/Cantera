using Cantera.Domain.Health;

namespace Cantera.Application.Health;

/// <summary>
/// V2-032 and V2-033. One calculation of visibility and requirement over one questionnaire and one
/// set of answers. The editor preview and the portal save call it, so a subquestion cannot be
/// visible in one place and hidden in the other.
/// </summary>
public static class HealthResolver
{
    public static HealthResolution Resolve(
        HealthQuestionnaireView questionnaire,
        IReadOnlyList<HealthAnswerInput> answers)
    {
        var answerByQuestion = answers
            .GroupBy(answer => answer.QuestionId)
            .ToDictionary(group => group.Key, group => group.Last());

        var conditionsByQuestion = questionnaire.Conditions
            .GroupBy(condition => condition.QuestionId)
            .ToDictionary(group => group.Key, group => group.ToList());

        var states = new List<HealthQuestionState>(questionnaire.Questions.Count);

        foreach (var question in questionnaire.Questions.Where(question => question.Active))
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
                        required = required
                            || condition.Effect == HealthWords.Condition(HealthConditionEffect.Required);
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

    public static bool IsAnswered(HealthAnswerInput answer) =>
        answer.OptionId is not null
        || !string.IsNullOrWhiteSpace(answer.TextValue)
        || answer.NumberValue is not null
        || answer.BooleanValue is not null;
}
