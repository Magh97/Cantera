using System.Text.Json.Nodes;
using Cantera.Application.Questionnaires;
using Cantera.Domain.Common;

namespace Cantera.UnitTests;

/// <summary>
/// T-064 and SCR-03. The dependent question is the whole mechanism: with the parent's answer false
/// the child is hidden; with it true the child appears, on the same questionnaire version. The seven
/// operators are evaluated as the write side validated them.
/// </summary>
public sealed class QuestionnaireResolverTests
{
    [Fact]
    public void A_dependent_question_appears_and_disappears_without_changing_the_version()
    {
        var auto = Question("auto", 1);
        var licencia = Question(
            "licencia",
            2,
            new QuestionnaireConditionView(auto.Id, "auto", "equals", "true"));

        var questionnaire = Questionnaire(auto, licencia);

        var withoutCar = QuestionnaireResolver.Resolve(
            questionnaire, null, new Dictionary<string, JsonNode?> { ["auto"] = JsonValue.Create(false) });

        var hidden = withoutCar.Questions.Single(question => question.Code == "licencia");
        Assert.False(hidden.Visible);
        Assert.Equal(1, hidden.QuestionnaireVersion);

        var withCar = QuestionnaireResolver.Resolve(
            questionnaire, null, new Dictionary<string, JsonNode?> { ["auto"] = JsonValue.Create(true) });

        var shown = withCar.Questions.Single(question => question.Code == "licencia");
        Assert.True(shown.Visible);
        Assert.Equal(1, shown.QuestionnaireVersion);
    }

    [Theory]
    [InlineData("equals", "3", 3)]
    [InlineData("not_equals", "4", 3)]
    [InlineData("is_true", null, true)]
    [InlineData("is_false", null, false)]
    [InlineData("greater_than", "5", 10)]
    [InlineData("less_than", "5", 3)]
    public void The_six_scalar_operators_hold_for_the_matching_answer(string op, string? value, object answer)
    {
        var parent = Question("parent", 1);
        var child = Question("child", 2, new QuestionnaireConditionView(parent.Id, "parent", op, value));

        var resolved = QuestionnaireResolver.Resolve(
            Questionnaire(parent, child),
            null,
            new Dictionary<string, JsonNode?> { ["parent"] = JsonValue.Create(answer) });

        Assert.True(resolved.Questions.Single(question => question.Code == "child").Visible);
    }

    [Fact]
    public void The_in_operator_holds_when_the_answer_is_one_of_the_values()
    {
        var parent = Question("parent", 1);
        var child = Question("child", 2, new QuestionnaireConditionView(parent.Id, "parent", "in", "[\"A\",\"B\"]"));

        var resolved = QuestionnaireResolver.Resolve(
            Questionnaire(parent, child),
            null,
            new Dictionary<string, JsonNode?> { ["parent"] = JsonValue.Create("B") });

        Assert.True(resolved.Questions.Single(question => question.Code == "child").Visible);
    }

    [Fact]
    public void A_hidden_parent_hides_its_grandchild_even_when_the_grandchild_condition_holds()
    {
        var auto = Question("auto", 1);
        var airbag = Question("airbag", 2, new QuestionnaireConditionView(auto.Id, "auto", "equals", "true"));
        var claim = Question("claim", 3, new QuestionnaireConditionView(airbag.Id, "airbag", "equals", "true"));

        var resolved = QuestionnaireResolver.Resolve(
            Questionnaire(auto, airbag, claim),
            null,
            new Dictionary<string, JsonNode?>
            {
                ["auto"] = JsonValue.Create(false),
                ["airbag"] = JsonValue.Create(true),
            });

        Assert.False(resolved.Questions.Single(question => question.Code == "airbag").Visible);
        Assert.False(resolved.Questions.Single(question => question.Code == "claim").Visible);
    }

    [Fact]
    public void The_merged_list_puts_general_before_the_job_and_keeps_each_order()
    {
        var general = Questionnaire(Question("g2", 2), Question("g1", 1));
        var job = Questionnaire(
            Question("j1", 1),
            Question("j2", 2),
            scope: "job");

        var resolved = QuestionnaireResolver.Resolve(general, job, new Dictionary<string, JsonNode?>());

        Assert.Equal(["g1", "g2", "j1", "j2"], resolved.Questions.Select(question => question.Code));
        Assert.Equal(["general", "general", "job", "job"], resolved.Questions.Select(question => question.Scope));
    }

    [Fact]
    public void A_code_cannot_appear_in_both_questionnaires()
    {
        var general = Questionnaire(Question("puesto", 1));
        var job = Questionnaire(new[] { Question("puesto", 1) }, "job");

        var refusal = Assert.Throws<DomainException>(() =>
            QuestionnaireResolver.Resolve(general, job, new Dictionary<string, JsonNode?>()));

        Assert.Equal(ErrorCodes.ValidationFailed, refusal.Code);
    }

    private static QuestionnaireView Questionnaire(
        params QuestionnaireQuestionView[] questions) =>
        Questionnaire(questions, "general");

    private static QuestionnaireView Questionnaire(
        QuestionnaireQuestionView first,
        QuestionnaireQuestionView second,
        QuestionnaireQuestionView? third = null,
        string scope = "general") =>
        new(
            Guid.CreateVersion7(),
            scope,
            null,
            $"Cuestionario {scope}",
            1,
            true,
            DateTimeOffset.UnixEpoch,
            new[] { first, second, third }.Where(question => question is not null).Select(question => question!).ToList());

    private static QuestionnaireView Questionnaire(
        QuestionnaireQuestionView[] questions,
        string scope) =>
        new(
            Guid.CreateVersion7(),
            scope,
            null,
            $"Cuestionario {scope}",
            1,
            true,
            DateTimeOffset.UnixEpoch,
            questions);

    private static QuestionnaireQuestionView Question(
        string code,
        short order,
        QuestionnaireConditionView? condition = null) =>
        new(
            Guid.CreateVersion7(),
            code,
            order,
            "text",
            $"Pregunta {code}",
            null,
            true,
            false,
            false,
            "[]",
            null,
            condition);
}
