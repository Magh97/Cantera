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
/// V2-033. The candidate reads the published questionnaire, saves a draft, cannot submit while a
/// required visible answer is missing, submits once and then the record is read-only. RH reads the
/// same record and the portal progress marks health complete.
/// </summary>
public sealed class HealthRecordTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public HealthRecordTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_candidate_saves_a_draft_submits_and_the_record_becomes_read_only()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var candidateId = await CandidateAsync();
        using var portal = PortalClient(factory, candidateId);

        var health = await portal.GetFromJsonAsync<HealthBody>("/api/v1/portal/health", CancellationToken.None);
        Assert.NotNull(health);
        Assert.Equal(3, health.Questions.Count);
        Assert.False(health.Submitted);

        var answers = health.Questions
            .Select(row => row.Question.Options.Single(option => option.Key == "yes").Id)
            .ToList();

        var draft = await SaveAsync(portal, [
            new { questionId = health.Questions[0].Question.Id, optionId = answers[0] },
        ], submit: false);
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        var draftBody = await draft.Content.ReadFromJsonAsync<HealthBody>(CancellationToken.None);
        Assert.False(draftBody!.Submitted);
        Assert.Equal(1, draftBody.Answered);

        var incomplete = await SaveAsync(portal, [
            new { questionId = health.Questions[0].Question.Id, optionId = answers[0] },
        ], submit: true);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, incomplete.StatusCode);

        var submitted = await SaveAsync(portal, [
            new { questionId = health.Questions[0].Question.Id, optionId = answers[0] },
            new { questionId = health.Questions[1].Question.Id, optionId = answers[1] },
            new { questionId = health.Questions[2].Question.Id, optionId = answers[2] },
        ], submit: true);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        var submittedBody = await submitted.Content.ReadFromJsonAsync<HealthBody>(CancellationToken.None);
        Assert.True(submittedBody!.Submitted);
        Assert.True(submittedBody.Complete);
        Assert.Empty(submittedBody.MissingRequired);

        var again = await SaveAsync(portal, [], submit: false);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var progress = await portal.GetFromJsonAsync<ProgressBody>(
            "/api/v1/portal/progress", CancellationToken.None);
        Assert.NotNull(progress);
        var healthSection = progress.Progress.Sections.Single(section => section.Key == "health");
        Assert.Equal("complete", healthSection.Status);

        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var rh = await admin.GetFromJsonAsync<HealthBody>(
            $"/api/v1/candidates/{candidateId}/health", CancellationToken.None);
        Assert.True(rh!.Submitted);
        Assert.True(rh.Complete);
    }

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, object[] answers, bool submit) =>
        client.PutAsJsonAsync("/api/v1/portal/health", new { answers, submit }, CancellationToken.None);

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
        candidate.Register($"Salud {suffix}", $"health-record-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return candidate.Id;
    }

    private HttpClient PortalClient(CanteraApiFactory factory, Guid candidateId)
    {
        var tokens = factory.Services.GetRequiredService<ISessionTokens>();
        var session = tokens.IssuePortal(candidateId, _fixture.Login.Id);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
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

    private sealed record HealthBody(
        int? Version,
        bool Submitted,
        bool Complete,
        int Answered,
        List<Guid> MissingRequired,
        List<HealthQuestionBody> Questions);

    private sealed record HealthQuestionBody(QuestionBody Question, bool Visible, bool Required);

    private sealed record QuestionBody(Guid Id, string Key, List<OptionBody> Options);

    private sealed record OptionBody(Guid Id, string Key, string Label);

    private sealed record ProgressBody(ProgressData Progress);

    private sealed record ProgressData(List<SectionBody> Sections);

    private sealed record SectionBody(string Key, string Status);

    private sealed record TokenBody(string AccessToken);
}
