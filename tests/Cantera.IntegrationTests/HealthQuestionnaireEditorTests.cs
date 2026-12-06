using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-030. The editor works on a draft: questions and options are editable until publishing; then the
/// version is read-only and the next draft starts at the following version. The previous published
/// version retires when the next one publishes.
/// </summary>
public sealed class HealthQuestionnaireEditorTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public HealthQuestionnaireEditorTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_draft_is_edited_published_and_the_published_version_is_read_only()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var created = await admin.PostAsync("/api/v1/health/questionnaires", null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var draft = await created.Content.ReadFromJsonAsync<QuestionnaireBody>(CancellationToken.None);
        Assert.Equal("draft", draft!.Status);

        var questionResponse = await admin.PostAsJsonAsync(
            $"/api/v1/health/questionnaires/{draft.Id}/questions",
            new { key = "allergy", text = "¿Tienes alguna alergia?", kind = "single_choice", required = true },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, questionResponse.StatusCode);
        var withQuestion = await questionResponse.Content.ReadFromJsonAsync<QuestionnaireBody>(CancellationToken.None);
        var question = Assert.Single(withQuestion!.Questions);
        Assert.Equal("allergy", question.Key);

        var optionResponse = await admin.PostAsJsonAsync(
            $"/api/v1/health/questions/{question.Id}/options",
            new { key = "yes", label = "Sí" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, optionResponse.StatusCode);
        var withOption = await optionResponse.Content.ReadFromJsonAsync<QuestionnaireBody>(CancellationToken.None);
        Assert.Single(Assert.Single(withOption!.Questions).Options);

        var updated = await admin.PatchAsJsonAsync(
            $"/api/v1/health/questions/{question.Id}",
            new { text = "¿Tienes alguna alergia diagnosticada?", position = 2 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        var published = await admin.PostAsync(
            $"/api/v1/health/questionnaires/{draft.Id}/publish", null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        var publishedBody = await published.Content.ReadFromJsonAsync<QuestionnaireBody>(CancellationToken.None);
        Assert.Equal("published", publishedBody!.Status);

        var refused = await admin.PatchAsJsonAsync(
            $"/api/v1/health/questions/{question.Id}",
            new { text = "Cambio tardío" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(ErrorCodes.Conflict, (await Error(refused)).Code);

        var next = await admin.PostAsync("/api/v1/health/questionnaires", null, CancellationToken.None);
        var nextDraft = await next.Content.ReadFromJsonAsync<QuestionnaireBody>(CancellationToken.None);
        Assert.Equal(draft.Version + 1, nextDraft!.Version);

        var nextQuestion = await admin.PostAsJsonAsync(
            $"/api/v1/health/questionnaires/{nextDraft.Id}/questions",
            new { key = "allergy", text = "¿Tienes alguna alergia?", kind = "single_choice", required = true },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, nextQuestion.StatusCode);

        var nextPublished = await admin.PostAsync(
            $"/api/v1/health/questionnaires/{nextDraft.Id}/publish", null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, nextPublished.StatusCode);

        var versions = await admin.GetFromJsonAsync<List<QuestionnaireBody>>(
            "/api/v1/health/questionnaires", CancellationToken.None);
        Assert.NotNull(versions);
        Assert.Equal("retired", versions.Single(row => row.Id == draft.Id).Status);
        Assert.Equal("published", versions.Single(row => row.Id == nextDraft.Id).Status);

        var retired = await admin.PostAsync(
            $"/api/v1/health/questionnaires/{nextDraft.Id}/retire", null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, retired.StatusCode);
        var retiredBody = await retired.Content.ReadFromJsonAsync<QuestionnaireBody>(CancellationToken.None);
        Assert.Equal("retired", retiredBody!.Status);
    }

    [Fact]
    public async Task A_recruiter_cannot_open_the_questionnaire_editor()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"health-recruiter-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);
        using var recruiter = await SignedInAsync(factory, email);

        var response = await recruiter.GetAsync("/api/v1/health/questionnaires", CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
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

    private sealed record QuestionnaireBody(
        Guid Id,
        int Version,
        string Status,
        List<QuestionBody> Questions);

    private sealed record QuestionBody(
        Guid Id,
        string Key,
        string Text,
        List<OptionBody> Options);

    private sealed record OptionBody(Guid Id, string Key, string Label);

    private sealed record ErrorBody(string Code);

    private sealed record TokenBody(string AccessToken);
}
