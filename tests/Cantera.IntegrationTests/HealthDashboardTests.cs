using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Cantera.Domain.Candidates;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-036. One dashboard snapshot over the published questionnaire: three candidates (two submitted,
/// one draft), the answer distribution per question, the rules and the procedures. Attending the
/// open procedure moves the counters, and each filter changes the procedure numbers without touching
/// the answer progress it does not describe.
/// </summary>
public sealed class HealthDashboardTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public HealthDashboardTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_dashboard_matches_the_answers_and_the_procedures_and_each_filter_moves_it()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var (completeId, completeName) = await CandidateAsync("Completo");
        await SubmitAsync(factory, completeId, allergy: true);

        var (secondId, secondName) = await CandidateAsync("Segundo");
        await SubmitAsync(factory, secondId, allergy: false);

        var (draftId, draftName) = await CandidateAsync("Borrador");
        await SaveDraftAsync(factory, draftId);

        var rules = await admin.GetFromJsonAsync<List<RuleBody>>(
            "/api/v1/health/rules", CancellationToken.None);
        var infonavit = Assert.Single(rules!, row => row.Key == "infonavit");
        var allergy = Assert.Single(rules!, row => row.Key == "allergy");

        var queue = await admin.GetFromJsonAsync<List<ProcedureBody>>(
            $"/api/v1/health/procedures?status=open&candidateId={completeId}",
            CancellationToken.None);
        var opened = Assert.Single(queue!);
        var attended = await admin.PostAsJsonAsync(
            $"/api/v1/health/procedures/{opened.Id}/attend",
            new { note = "Revisión terminada." },
            CancellationToken.None);
        attended.EnsureSuccessStatusCode();

        var dashboard = await admin.GetFromJsonAsync<DashboardBody>(
            "/api/v1/health/dashboard", CancellationToken.None);
        Assert.NotNull(dashboard);
        Assert.Equal(3, dashboard.Totals.Candidates);
        Assert.Equal(2, dashboard.Totals.Submitted);
        Assert.Equal(1, dashboard.Totals.Drafts);
        Assert.Equal(2, dashboard.Totals.Complete);
        Assert.Equal(0, dashboard.Totals.Incomplete);
        Assert.Equal(0, dashboard.Totals.OpenProcedures);
        Assert.Equal(1, dashboard.Totals.AttendedProcedures);

        var allergyQuestion = Assert.Single(dashboard.Questions, row => row.Key == "allergy");
        Assert.Equal(3, allergyQuestion.Answered);
        Assert.Equal(2, Assert.Single(allergyQuestion.Distribution, row => row.Key == "yes").Count);
        Assert.Equal(1, Assert.Single(allergyQuestion.Distribution, row => row.Key == "no").Count);

        var infonavitQuestion = Assert.Single(dashboard.Questions, row => row.Key == "infonavit");
        Assert.Equal(2, infonavitQuestion.Answered);
        Assert.Equal(0, Assert.Single(infonavitQuestion.Distribution, row => row.Key == "yes").Count);

        var allergyRule = Assert.Single(dashboard.Rules, row => row.RuleId == allergy.Id);
        Assert.Equal(1, allergyRule.Attended);
        Assert.Equal(0, allergyRule.Open);

        var completeRow = Assert.Single(dashboard.Candidates, row => row.CandidateId == completeId);
        Assert.Equal(completeName, completeRow.CandidateName);
        Assert.Equal("submitted", completeRow.Status);
        Assert.True(completeRow.Complete);
        Assert.Equal(1, completeRow.AttendedProcedures);

        var draftRow = Assert.Single(dashboard.Candidates, row => row.CandidateId == draftId);
        Assert.Equal(draftName, draftRow.CandidateName);
        Assert.Equal("draft", draftRow.Status);
        Assert.False(draftRow.Complete);
        Assert.Equal(1, draftRow.Answered);
        Assert.Equal(3, draftRow.Required);

        var openOnly = await admin.GetFromJsonAsync<DashboardBody>(
            "/api/v1/health/dashboard?status=open", CancellationToken.None);
        Assert.Equal(0, openOnly!.Totals.AttendedProcedures);
        Assert.Equal(0, openOnly.Totals.OpenProcedures);
        Assert.Equal(0, Assert.Single(openOnly.Candidates, row => row.CandidateId == completeId).AttendedProcedures);

        var attendedOnly = await admin.GetFromJsonAsync<DashboardBody>(
            $"/api/v1/health/dashboard?status=attended&ruleId={allergy.Id}", CancellationToken.None);
        Assert.Equal(1, attendedOnly!.Totals.AttendedProcedures);
        Assert.Equal(3, attendedOnly.Candidates.Count);

        var otherRule = await admin.GetFromJsonAsync<DashboardBody>(
            $"/api/v1/health/dashboard?ruleId={infonavit.Id}", CancellationToken.None);
        Assert.Equal(0, otherRule!.Totals.OpenProcedures);
        Assert.Equal(0, otherRule.Totals.AttendedProcedures);
        Assert.Single(otherRule.Rules);

        var secondRow = Assert.Single(dashboard.Candidates, row => row.CandidateId == secondId);
        Assert.Equal(secondName, secondRow.CandidateName);
        Assert.Equal("submitted", secondRow.Status);
        Assert.True(secondRow.Complete);
    }

    [Fact]
    public async Task An_unknown_status_is_refused_and_a_recruiter_cannot_read_the_dashboard()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var invalid = await admin.GetAsync(
            "/api/v1/health/dashboard?status=closed", CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"health-dashboard-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);
        using var recruiter = await SignedInAsync(factory, email);

        var response = await recruiter.GetAsync("/api/v1/health/dashboard", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task<(Guid Id, string Name)> CandidateAsync(string prefix)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var name = $"{prefix} {suffix}";

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register(name, $"health-dashboard-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (candidate.Id, name);
    }

    private async Task SubmitAsync(CanteraApiFactory factory, Guid candidateId, bool allergy)
    {
        using var portal = PortalClient(factory, candidateId);
        var answers = await AnswersAsync(portal, includeAll: true, allergyYes: allergy);

        var response = await portal.PutAsJsonAsync(
            "/api/v1/portal/health", new { answers, submit = true }, CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    private async Task SaveDraftAsync(CanteraApiFactory factory, Guid candidateId)
    {
        using var portal = PortalClient(factory, candidateId);
        var answers = await AnswersAsync(portal, includeAll: false, allergyYes: true);

        var response = await portal.PutAsJsonAsync(
            "/api/v1/portal/health", new { answers, submit = false }, CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    private static async Task<List<object>> AnswersAsync(
        HttpClient portal, bool includeAll, bool allergyYes)
    {
        var health = await portal.GetFromJsonAsync<HealthBody>("/api/v1/portal/health", CancellationToken.None);
        Assert.NotNull(health);

        var answers = new List<object>();

        foreach (var row in health.Questions)
        {
            var isAllergy = row.Question.Key == "allergy";

            if (!isAllergy && !includeAll)
            {
                continue;
            }

            var key = isAllergy && allergyYes ? "yes" : "no";
            answers.Add(new
            {
                questionId = row.Question.Id,
                optionId = row.Question.Options.Single(option => option.Key == key).Id,
            });
        }

        return answers;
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

    private sealed record DashboardBody(
        Guid? QuestionnaireId,
        int? Version,
        TotalsBody Totals,
        List<CandidateRow> Candidates,
        List<QuestionRow> Questions,
        List<RuleRow> Rules);

    private sealed record TotalsBody(
        int Candidates,
        int Submitted,
        int Drafts,
        int Complete,
        int Incomplete,
        int OpenProcedures,
        int AttendedProcedures);

    private sealed record CandidateRow(
        Guid CandidateId,
        string CandidateName,
        string Status,
        int Answered,
        int Required,
        int Missing,
        bool Complete,
        int OpenProcedures,
        int AttendedProcedures);

    private sealed record QuestionRow(
        Guid QuestionId,
        string Key,
        string Text,
        int Answered,
        List<OptionCount> Distribution);

    private sealed record OptionCount(Guid OptionId, string Key, string Label, int Count);

    private sealed record RuleRow(
        Guid RuleId,
        string Key,
        string Name,
        string ProcedureKey,
        string Priority,
        int Open,
        int Attended);

    private sealed record RuleBody(Guid Id, string Key);

    private sealed record ProcedureBody(Guid Id);

    private sealed record HealthBody(List<HealthQuestionBody> Questions);

    private sealed record HealthQuestionBody(QuestionBody Question);

    private sealed record QuestionBody(Guid Id, string Key, List<OptionBody> Options);

    private sealed record OptionBody(Guid Id, string Key);

    private sealed record TokenBody(string AccessToken);
}
