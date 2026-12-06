using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Common;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-032. A subquestion appears only when its parent answer matches; while hidden it is not
/// required, and a required visible one that lacks an answer is reported as missing. The condition
/// graph refuses a cycle.
/// </summary>
public sealed class HealthConditionTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public HealthConditionTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_hidden_required_question_does_not_block_and_a_visible_one_does()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var draft = await CreateDraftAsync(admin);
        var parent = await AddQuestionAsync(admin, draft.Id, "allergy", "¿Tienes alguna alergia?", "single_choice");
        var yes = await AddOptionAsync(admin, parent.Id, "yes", "Sí");
        var child = await AddQuestionAsync(admin, draft.Id, "detail", "¿Cuál alergia?", "text");

        await AddConditionAsync(admin, child.Id, parent.Id, yes.Id, "visible");

        var hidden = await ResolveAsync(admin, draft.Id, []);
        var hiddenChild = Assert.Single(hidden.Questions, row => row.QuestionId == child.Id);
        Assert.False(hiddenChild.Visible);
        Assert.False(hiddenChild.Required);
        Assert.DoesNotContain(child.Id, hidden.MissingRequired);

        var visible = await ResolveAsync(admin, draft.Id, [new { questionId = parent.Id, optionId = yes.Id }]);
        var visibleChild = Assert.Single(visible.Questions, row => row.QuestionId == child.Id);
        Assert.True(visibleChild.Visible);
        Assert.True(visibleChild.Required);
        Assert.Contains(child.Id, visible.MissingRequired);

        var answered = await ResolveAsync(admin, draft.Id, [
            new { questionId = parent.Id, optionId = yes.Id },
            new { questionId = child.Id, textValue = "Polen" },
        ]);
        Assert.Empty(answered.MissingRequired);
    }

    [Fact]
    public async Task A_condition_cycle_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var draft = await CreateDraftAsync(admin);
        var first = await AddQuestionAsync(admin, draft.Id, "first", "Primera", "single_choice");
        var firstYes = await AddOptionAsync(admin, first.Id, "yes", "Sí");
        var second = await AddQuestionAsync(admin, draft.Id, "second", "Segunda", "single_choice");
        var secondYes = await AddOptionAsync(admin, second.Id, "yes", "Sí");

        await AddConditionAsync(admin, second.Id, first.Id, firstYes.Id, "visible");

        var response = await admin.PostAsJsonAsync(
            $"/api/v1/health/questions/{first.Id}/conditions",
            new { parentQuestionId = second.Id, parentOptionId = secondYes.Id, effect = "visible" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ErrorCodes.Conflict, (await Error(response)).Code);
    }

    private static async Task<QuestionnaireBody> CreateDraftAsync(HttpClient client)
    {
        var response = await client.PostAsync("/api/v1/health/questionnaires", null, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<QuestionnaireBody>(CancellationToken.None))!;
    }

    private static async Task<QuestionBody> AddQuestionAsync(
        HttpClient client, Guid questionnaireId, string key, string text, string kind)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/v1/health/questionnaires/{questionnaireId}/questions",
            new { key, text, kind, required = true },
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<QuestionnaireBody>(CancellationToken.None);
        return body!.Questions.Single(row => row.Key == key);
    }

    private static async Task<OptionBody> AddOptionAsync(
        HttpClient client, Guid questionId, string key, string label)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/v1/health/questions/{questionId}/options",
            new { key, label },
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<QuestionnaireBody>(CancellationToken.None);
        return body!.Questions.Single(row => row.Id == questionId).Options.Single(row => row.Key == key);
    }

    private static async Task AddConditionAsync(
        HttpClient client, Guid questionId, Guid parentQuestionId, Guid parentOptionId, string effect)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/v1/health/questions/{questionId}/conditions",
            new { parentQuestionId, parentOptionId, effect },
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    private static async Task<ResolutionBody> ResolveAsync(
        HttpClient client, Guid questionnaireId, object[] answers)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/v1/health/questionnaires/{questionnaireId}/resolve",
            answers,
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ResolutionBody>(CancellationToken.None))!;
    }

    private static async Task<ErrorBody> Error(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!;

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record QuestionnaireBody(Guid Id, List<QuestionBody> Questions);

    private sealed record QuestionBody(Guid Id, string Key, List<OptionBody> Options);

    private sealed record OptionBody(Guid Id, string Key, string Label);

    private sealed record ResolutionBody(List<StateBody> Questions, List<Guid> MissingRequired);

    private sealed record StateBody(Guid QuestionId, bool Visible, bool Required, bool Answered);

    private sealed record ErrorBody(string Code);

    private sealed record TokenBody(string AccessToken);
}
