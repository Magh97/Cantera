using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Cantera.Domain.Candidates;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Health;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-040. The health surface answers 403 to every role that is not RH or Administration, and one
/// tenant reads nothing of another: its dashboard, its answers, its procedures and its read log stay
/// inside the tenant that wrote them.
/// </summary>
public sealed class HealthSecurityTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public HealthSecurityTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_recruiter_gets_403_on_every_health_surface()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"health-security-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);
        using var recruiter = await SignedInAsync(factory, email);
        var candidate = Guid.NewGuid();
        var procedure = Guid.NewGuid();

        var requests = new (string Method, string Path, object? Body)[]
        {
            ("GET", "/api/v1/health/questionnaires", null),
            ("GET", "/api/v1/health/rules", null),
            ("GET", "/api/v1/health/procedures", null),
            ("GET", "/api/v1/health/dashboard", null),
            ("GET", "/api/v1/health/access-log", null),
            ("GET", "/api/v1/health/export", null),
            ("GET", $"/api/v1/candidates/{candidate}/health", null),
            ("POST", $"/api/v1/health/procedures/{procedure}/attend", new { note = "Intento." }),
            ("PATCH", $"/api/v1/health/procedures/{procedure}", new { priority = "low" }),
            ("POST", "/api/v1/health/questionnaires", new { }),
        };

        foreach (var (method, path, body) in requests)
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);

            if (body is not null)
            {
                request.Content = JsonContent.Create(body);
            }

            var response = await recruiter.SendAsync(request, CancellationToken.None);
            Assert.True(
                response.StatusCode == HttpStatusCode.Forbidden,
                $"{method} {path} answered {(int)response.StatusCode} instead of 403.");
        }
    }

    [Fact]
    public async Task Another_tenant_reads_none_of_the_health_of_the_first()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (candidateId, _) = await CandidateAsync();
        await SubmitAsync(factory, candidateId);

        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var mine = await admin.GetFromJsonAsync<DashboardBody>(
            "/api/v1/health/dashboard", CancellationToken.None);
        Assert.NotNull(mine);
        Assert.Contains(mine.Candidates, row => row.CandidateId == candidateId);

        await using var db = _fixture.CreateContext();
        var acme = new CurrentTenant();
        acme.Bind(_fixture.Acme.Id);

        var dashboard = new EfHealthDashboardDirectory(db, acme);
        var other = await dashboard.GetAsync(null, null, CancellationToken.None);

        Assert.NotNull(other.QuestionnaireId);
        Assert.Equal(0, other.Totals.Candidates);
        Assert.DoesNotContain(other.Candidates, row => row.CandidateId == candidateId);
        Assert.DoesNotContain(other.Rules, row => row.Attended + row.Open > 0);

        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);
        Assert.False(await db.HealthAnswers.AnyAsync(row => row.CandidateId == candidateId));
        Assert.False(await db.HealthProcedures.AnyAsync(row => row.CandidateId == candidateId));
        Assert.False(await db.HealthAccessLogs.AnyAsync(row => row.CandidateId == candidateId));
        await transaction.CommitAsync();
    }

    private async Task<(Guid Id, string Name)> CandidateAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var name = $"Seguridad {suffix}";

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register(name, $"health-security-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (candidate.Id, name);
    }

    private async Task SubmitAsync(CanteraApiFactory factory, Guid candidateId)
    {
        var tokens = factory.Services.GetRequiredService<ISessionTokens>();
        var session = tokens.IssuePortal(candidateId, _fixture.Login.Id);

        using var portal = factory.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        var health = await portal.GetFromJsonAsync<HealthBody>("/api/v1/portal/health", CancellationToken.None);
        Assert.NotNull(health);

        var answers = health.Questions.Select(row => new
        {
            questionId = row.Question.Id,
            optionId = row.Question.Options.Single(option => option.Key == "yes").Id,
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

    private sealed record DashboardBody(List<CandidateRow> Candidates, List<RuleRow> Rules);

    private sealed record CandidateRow(Guid CandidateId);

    private sealed record RuleRow(int Open, int Attended);

    private sealed record HealthBody(List<HealthQuestionBody> Questions);

    private sealed record HealthQuestionBody(QuestionBody Question);

    private sealed record QuestionBody(Guid Id, string Key, List<OptionBody> Options);

    private sealed record OptionBody(Guid Id, string Key);

    private sealed record TokenBody(string AccessToken);
}
