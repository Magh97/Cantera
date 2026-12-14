using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Cantera.Domain.Candidates;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// S-02. Health free text and numbers are sealed in the database and decoded on the way out: the
/// raw row never holds the answer a candidate typed.
/// </summary>
public sealed class HealthAtRestTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public HealthAtRestTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_text_and_a_number_answer_are_encrypted_at_rest_and_decode_on_read()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var draftResponse = await admin.PostAsync(
            "/api/v1/health/questionnaires", content: null, CancellationToken.None);
        draftResponse.EnsureSuccessStatusCode();
        var draft = (await draftResponse.Content.ReadFromJsonAsync<QuestionnaireBody>(CancellationToken.None))!;

        var textQuestion = await AddQuestionAsync(admin, draft.Id, "detail", "¿Cuál alergia?", "text");
        var numberQuestion = await AddQuestionAsync(admin, draft.Id, "weight", "Peso en kilos", "number");

        var published = await admin.PostAsync(
            $"/api/v1/health/questionnaires/{draft.Id}/publish", content: null, CancellationToken.None);
        published.EnsureSuccessStatusCode();

        var candidateId = await CandidateAsync();
        var tokens = factory.Services.GetRequiredService<ISessionTokens>();
        var session = tokens.IssuePortal(candidateId, _fixture.Login.Id);
        using var portal = factory.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        var saved = await portal.PutAsJsonAsync(
            "/api/v1/portal/health",
            new
            {
                answers = new object[]
                {
                    new { questionId = textQuestion.Id, textValue = "Polen" },
                    new { questionId = numberQuestion.Id, numberValue = 72.5m },
                },
                submit = false,
            },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var rows = await db.HealthAnswers.AsNoTracking()
                .Where(row => row.CandidateId == candidateId)
                .ToListAsync();

            var textRow = Assert.Single(rows, row => row.QuestionId == textQuestion.Id);
            Assert.StartsWith("enc:v1:", textRow.TextValue, StringComparison.Ordinal);
            Assert.DoesNotContain("Polen", textRow.TextValue, StringComparison.Ordinal);
            Assert.Null(textRow.NumberValue);

            var numberRow = Assert.Single(rows, row => row.QuestionId == numberQuestion.Id);
            Assert.StartsWith("num:v1:", numberRow.TextValue, StringComparison.Ordinal);
            Assert.DoesNotContain("72.5", numberRow.TextValue, StringComparison.Ordinal);
            Assert.Null(numberRow.NumberValue);
        }

        var read = await portal.GetFromJsonAsync<HealthBody>("/api/v1/portal/health", CancellationToken.None);
        var textAnswer = Assert.Single(read!.Questions, row => row.Question.Id == textQuestion.Id).Answer;
        var numberAnswer = Assert.Single(read.Questions, row => row.Question.Id == numberQuestion.Id).Answer;
        Assert.Equal("Polen", textAnswer!.TextValue);
        Assert.Equal(72.5m, numberAnswer!.NumberValue);
    }

    private static async Task<QuestionBody> AddQuestionAsync(
        HttpClient admin, Guid questionnaireId, string key, string text, string kind)
    {
        var response = await admin.PostAsJsonAsync(
            $"/api/v1/health/questionnaires/{questionnaireId}/questions",
            new { key, text, kind, required = true },
            CancellationToken.None);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<QuestionnaireBody>(CancellationToken.None);
        return body!.Questions.Single(row => row.Key == key);
    }

    private async Task<Guid> CandidateAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register($"Salud {suffix}", $"health-at-rest-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return candidate.Id;
    }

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

    private sealed record QuestionBody(Guid Id, string Key);

    private sealed record HealthBody(List<HealthQuestionBody> Questions);

    private sealed record HealthQuestionBody(QuestionBody Question, AnswerBody? Answer);

    private sealed record AnswerBody(string? TextValue, decimal? NumberValue);

    private sealed record TokenBody(string AccessToken);
}
