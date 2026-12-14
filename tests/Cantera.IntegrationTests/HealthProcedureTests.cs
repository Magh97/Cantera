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
/// V2-034. A submitted answer opens the procedure its rule names. RH sees it in the queue with the
/// candidate, the priority and the alert, assigns a responsible, leaves the note when attending it
/// and then the procedure is closed; a closed one refuses another change and a recruiter cannot
/// reach the queue.
/// </summary>
public sealed class HealthProcedureTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public HealthProcedureTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_matching_answer_opens_the_procedure_that_RH_assigns_and_attends()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (candidateId, candidateName) = await CandidateAsync();
        using var portal = PortalClient(factory, candidateId);

        await SubmitAsync(portal, answerAllergy: true);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var adminId = await AdminIdAsync();

        var open = await admin.GetFromJsonAsync<List<ProcedureBody>>(
            $"/api/v1/health/procedures?status=open&candidateId={candidateId}",
            CancellationToken.None);
        Assert.NotNull(open);
        var procedure = Assert.Single(open);
        Assert.Equal(candidateName, procedure.CandidateName);
        Assert.Equal("Alergia declarada", procedure.RuleName);
        Assert.Equal("medical_review", procedure.ProcedureKey);
        Assert.Equal("high", procedure.Priority);
        Assert.Equal("open", procedure.Status);

        var onlyHigh = await admin.GetFromJsonAsync<List<ProcedureBody>>(
            $"/api/v1/health/procedures?candidateId={candidateId}&priority=high",
            CancellationToken.None);
        Assert.Single(onlyHigh!);

        var detail = await admin.GetFromJsonAsync<DetailBody>(
            $"/api/v1/health/procedures/{procedure.Id}", CancellationToken.None);
        Assert.NotNull(detail);
        Assert.Contains(detail.Log, entry => entry.Action == "opened" && entry.ActorName is null);

        var assigned = await admin.PatchAsJsonAsync(
            $"/api/v1/health/procedures/{procedure.Id}",
            new { assignedTo = adminId, notes = "Revisión inicial." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        var assignedBody = await assigned.Content.ReadFromJsonAsync<DetailBody>(CancellationToken.None);
        Assert.Equal(adminId, assignedBody!.Procedure.AssignedTo);
        Assert.NotNull(assignedBody.Procedure.AssignedToName);
        Assert.Equal("Revisión inicial.", assignedBody.Procedure.Notes);
        Assert.Equal("assigned", assignedBody.Log[^1].Action);

        var emptyNote = await admin.PostAsJsonAsync(
            $"/api/v1/health/procedures/{procedure.Id}/attend",
            new { note = " " },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, emptyNote.StatusCode);

        var attended = await admin.PostAsJsonAsync(
            $"/api/v1/health/procedures/{procedure.Id}/attend",
            new { note = "Se revisó la alergia." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, attended.StatusCode);
        var attendedBody = await attended.Content.ReadFromJsonAsync<DetailBody>(CancellationToken.None);
        Assert.Equal("attended", attendedBody!.Procedure.Status);
        Assert.NotNull(attendedBody.Procedure.AttendedAt);
        Assert.NotNull(attendedBody.Procedure.AttendedByName);
        Assert.Equal("Se revisó la alergia.", attendedBody.Procedure.Notes);
        Assert.Equal("attended", attendedBody.Log[^1].Action);
        Assert.Equal("Se revisó la alergia.", attendedBody.Log[^1].Note);

        // S-02. The note and the log entry are sealed at rest and read back decrypted.
        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var procedureRow = await db.HealthProcedures.AsNoTracking()
                .SingleAsync(row => row.Id == procedure.Id);
            Assert.StartsWith("enc:v1:", procedureRow.Notes, StringComparison.Ordinal);
            Assert.DoesNotContain("Se revisó la alergia.", procedureRow.Notes, StringComparison.Ordinal);

            var logRow = await db.HealthProcedureLogs.AsNoTracking()
                .SingleAsync(row => row.ProcedureId == procedure.Id && row.Action == "attended");
            Assert.StartsWith("enc:v1:", logRow.Note, StringComparison.Ordinal);
            Assert.DoesNotContain("Se revisó la alergia.", logRow.Note, StringComparison.Ordinal);
        }

        var again = await admin.PostAsJsonAsync(
            $"/api/v1/health/procedures/{procedure.Id}/attend",
            new { note = "Otra vez." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var edit = await admin.PatchAsJsonAsync(
            $"/api/v1/health/procedures/{procedure.Id}",
            new { priority = "low" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);

        var emptyQueue = await admin.GetFromJsonAsync<List<ProcedureBody>>(
            $"/api/v1/health/procedures?status=open&candidateId={candidateId}",
            CancellationToken.None);
        Assert.Empty(emptyQueue!);
    }

    [Fact]
    public async Task A_recruiter_cannot_read_the_procedure_queue()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"health-procedures-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);
        using var recruiter = await SignedInAsync(factory, email);

        var list = await recruiter.GetAsync("/api/v1/health/procedures", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
    }

    private static async Task SubmitAsync(HttpClient portal, bool answerAllergy)
    {
        var health = await portal.GetFromJsonAsync<HealthBody>("/api/v1/portal/health", CancellationToken.None);
        Assert.NotNull(health);

        Guid Option(Guid questionId, string key) =>
            health.Questions.Single(row => row.Question.Id == questionId)
                .Question.Options.Single(option => option.Key == key).Id;

        var answers = health.Questions.Select(row =>
        {
            var yes = row.Question.Key == "allergy" ? answerAllergy : false;
            return new
            {
                questionId = row.Question.Id,
                optionId = Option(row.Question.Id, yes ? "yes" : "no"),
            };
        }).ToList();

        var response = await portal.PutAsJsonAsync(
            "/api/v1/portal/health", new { answers, submit = true }, CancellationToken.None);
        response.EnsureSuccessStatusCode();
    }

    private async Task<(Guid Id, string Name)> CandidateAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var name = $"Procedimiento {suffix}";

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register(name, $"health-procedure-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (candidate.Id, name);
    }

    private async Task<Guid> AdminIdAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var id = await db.UserAccounts.AsNoTracking()
            .Where(user => user.Email == PostgresFixture.LoginEmail)
            .Select(user => user.Id)
            .SingleAsync();
        await transaction.CommitAsync();

        return id;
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

    private sealed record HealthBody(List<HealthQuestionBody> Questions);

    private sealed record HealthQuestionBody(QuestionBody Question);

    private sealed record QuestionBody(Guid Id, string Key, List<OptionBody> Options);

    private sealed record OptionBody(Guid Id, string Key);

    private sealed record ProcedureBody(
        Guid Id,
        Guid CandidateId,
        string CandidateName,
        string RuleName,
        string ProcedureKey,
        string Status,
        string Priority,
        string? Notes,
        Guid? AssignedTo,
        string? AssignedToName,
        DateTimeOffset? AttendedAt,
        string? AttendedByName);

    private sealed record DetailBody(ProcedureBody Procedure, List<LogBody> Log);

    private sealed record LogBody(string Action, string? Note, string? ActorName);

    private sealed record TokenBody(string AccessToken);
}
