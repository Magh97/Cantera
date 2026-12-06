using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Cantera.Application.Abstractions;
using Cantera.Domain.Candidates;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-037. The Excel repeats the dashboard figures and adds the answer and procedure rows the
/// dashboard summarizes. The status filter narrows the procedures sheet, and every export leaves an
/// audit entry with its filters and counts.
/// </summary>
public sealed class HealthExportTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public HealthExportTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_workbook_matches_the_dashboard_and_the_filters_and_leaves_an_audit_entry()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var (candidateId, candidateName) = await CandidateAsync();
        await SubmitAsync(factory, candidateId, allergy: true);

        var response = await admin.GetAsync("/api/v1/health/export", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("salud-", response.Content.Headers.ContentDisposition?.FileName ?? string.Empty);
        Assert.EndsWith(".xlsx", (response.Content.Headers.ContentDisposition?.FileName ?? string.Empty).Trim('"'));

        using var workbook = new XLWorkbook(new MemoryStream(
            await response.Content.ReadAsByteArrayAsync(CancellationToken.None)));

        var progress = workbook.Worksheet("Progreso");
        Assert.Equal(candidateName, progress.Cell(2, 1).GetString());
        Assert.Equal("Enviado", progress.Cell(2, 2).GetString());
        Assert.Equal(3, progress.Cell(2, 3).GetValue<int>());
        Assert.Equal(3, progress.Cell(2, 4).GetValue<int>());
        Assert.Equal(0, progress.Cell(2, 5).GetValue<int>());
        Assert.Equal("Sí", progress.Cell(2, 6).GetString());
        Assert.Equal(1, progress.Cell(2, 7).GetValue<int>());
        Assert.Equal(0, progress.Cell(2, 8).GetValue<int>());

        var answers = workbook.Worksheet("Respuestas");
        Assert.Equal(3, answers.LastRowUsed()!.RowNumber() - 1);
        var allergy = Enumerable.Range(2, 3)
            .Select(row => (Question: answers.Cell(row, 2).GetString(), Answer: answers.Cell(row, 3).GetString()))
            .Single(row => row.Question.Contains("alergia"));
        Assert.Equal("Sí", allergy.Answer);

        var procedures = workbook.Worksheet("Procedimientos");
        Assert.Equal(2, procedures.LastRowUsed()!.RowNumber());
        Assert.Equal(candidateName, procedures.Cell(2, 1).GetString());
        Assert.Equal("Alergia declarada", procedures.Cell(2, 2).GetString());
        Assert.Equal("medical_review", procedures.Cell(2, 3).GetString());
        Assert.Equal("Alta", procedures.Cell(2, 4).GetString());
        Assert.Equal("Pendiente", procedures.Cell(2, 5).GetString());
        Assert.False(string.IsNullOrWhiteSpace(procedures.Cell(2, 6).GetString()));
        Assert.Equal(string.Empty, procedures.Cell(2, 7).GetString());

        var distribution = workbook.Worksheet("Distribución");
        var yes = Enumerable.Range(2, distribution.LastRowUsed()!.RowNumber() - 1)
            .Select(row => (Question: distribution.Cell(row, 1).GetString(), Option: distribution.Cell(row, 2).GetString(), Total: distribution.Cell(row, 3).GetValue<int>()))
            .Single(row => row.Question.Contains("alergia") && row.Option == "Sí");
        Assert.Equal(1, yes.Total);

        var audit = await admin.GetFromJsonAsync<JsonElement>(
            "/api/v1/audit?entity=health_export", CancellationToken.None);
        var exported = Assert.Single(
            audit.EnumerateArray(),
            entry => entry.GetProperty("action").GetString() == "export");
        var detail = await admin.GetFromJsonAsync<JsonElement>(
            $"/api/v1/audit/{exported.GetProperty("id").GetGuid()}", CancellationToken.None);
        using var snapshot = JsonDocument.Parse(detail.GetProperty("after").GetString()!);
        Assert.Equal(1, snapshot.RootElement.GetProperty("procedures").GetInt32());
        Assert.Equal(3, snapshot.RootElement.GetProperty("answers").GetInt32());
        Assert.Equal(1, snapshot.RootElement.GetProperty("candidates").GetInt32());

        var attendedOnly = await admin.GetAsync(
            "/api/v1/health/export?status=attended", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, attendedOnly.StatusCode);

        using var attendedBook = new XLWorkbook(new MemoryStream(
            await attendedOnly.Content.ReadAsByteArrayAsync(CancellationToken.None)));
        Assert.Equal(1, attendedBook.Worksheet("Procedimientos").LastRowUsed()!.RowNumber());
    }

    [Fact]
    public async Task A_recruiter_cannot_export_and_an_unknown_status_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var invalid = await admin.GetAsync(
            "/api/v1/health/export?status=closed", CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"health-export-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);
        using var recruiter = await SignedInAsync(factory, email);

        var response = await recruiter.GetAsync("/api/v1/health/export", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task<(Guid Id, string Name)> CandidateAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var name = $"Exporta {suffix}";

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register(name, $"health-export-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (candidate.Id, name);
    }

    private async Task SubmitAsync(CanteraApiFactory factory, Guid candidateId, bool allergy)
    {
        var tokens = factory.Services.GetRequiredService<ISessionTokens>();
        var session = tokens.IssuePortal(candidateId, _fixture.Login.Id);

        using var portal = factory.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        var health = await portal.GetFromJsonAsync<HealthBody>("/api/v1/portal/health", CancellationToken.None);
        Assert.NotNull(health);

        var answers = health.Questions.Select(row =>
        {
            var key = row.Question.Key == "allergy" && allergy ? "yes" : "no";
            return new
            {
                questionId = row.Question.Id,
                optionId = row.Question.Options.Single(option => option.Key == key).Id,
            };
        }).ToList();

        var response = await portal.PutAsJsonAsync(
            "/api/v1/portal/health", new { answers, submit = true }, CancellationToken.None);
        response.EnsureSuccessStatusCode();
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

    private sealed record TokenBody(string AccessToken);
}
