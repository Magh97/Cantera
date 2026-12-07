using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Interviews;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-059. A required interview without a result holds the application; recording passed closes the
/// stage and the move goes through. The agenda lists the pending interview of the panel member.
/// </summary>
public sealed class InterviewResultTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public InterviewResultTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_pending_interview_blocks_the_move_until_the_result_is_recorded()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var seed = await SeedAsync();

        var blocked = await admin.PostAsJsonAsync(
            $"/api/v1/applications/{seed.ApplicationId}/move",
            new { toStageId = seed.ScreeningStageId, reasonCode = (string?)null },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        var agenda = await admin.GetFromJsonAsync<List<AgendaBody>>(
            $"/api/v1/interviews?interviewerId={seed.InterviewerId}&pendingOnly=true", CancellationToken.None);
        Assert.Contains(agenda!, row => row.Id == seed.InterviewId);

        var outsiderEmail = $"result-outsider-{Guid.NewGuid().ToString("N")[..6]}@login.test";
        await _fixture.CreateUserAsync(outsiderEmail, Password);
        using var outsider = await SignedInAsync(factory, outsiderEmail);

        var notPanel = await outsider.PostAsJsonAsync(
            $"/api/v1/interviews/{seed.InterviewId}/result",
            new { result = "passed", note = "Intento." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, notPanel.StatusCode);

        var completed = await admin.PostAsJsonAsync(
            $"/api/v1/interviews/{seed.InterviewId}/result",
            new { result = "failed", note = "No llegó." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);

        var result = await admin.PostAsJsonAsync(
            $"/api/v1/interviews/{seed.InterviewId}/result",
            new { result = "passed", note = "Cumple el perfil." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, result.StatusCode);

        var after = await admin.GetFromJsonAsync<List<AgendaBody>>(
            $"/api/v1/interviews?interviewerId={seed.InterviewerId}&pendingOnly=true", CancellationToken.None);
        Assert.DoesNotContain(after!, row => row.Id == seed.InterviewId);

        var withResult = await admin.GetFromJsonAsync<List<AgendaBody>>(
            $"/api/v1/interviews?interviewerId={seed.InterviewerId}", CancellationToken.None);
        var answered = Assert.Single(withResult!, row => row.Id == seed.InterviewId);
        Assert.Equal("Entrevista técnica", answered.Stage);
        Assert.Equal("failed", answered.Result);
        Assert.Contains("Administrador", answered.Panel);

        var otherDay = Uri.EscapeDataString(_fixture.Clock.UtcNow.AddDays(10).ToString("O"));
        var later = Uri.EscapeDataString(_fixture.Clock.UtcNow.AddDays(11).ToString("O"));
        var emptyDay = await admin.GetFromJsonAsync<List<AgendaBody>>(
            $"/api/v1/interviews?from={otherDay}&to={later}", CancellationToken.None);
        Assert.DoesNotContain(emptyDay!, row => row.Id == seed.InterviewId);

        var moved = await admin.PostAsJsonAsync(
            $"/api/v1/applications/{seed.ApplicationId}/move",
            new { toStageId = seed.ScreeningStageId, reasonCode = (string?)null },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
    }

    private async Task<Seed> SeedAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var stages = await db.PipelineStages.OrderBy(row => row.Position).ToListAsync();
        var received = stages.Single(row => row.Key == "received");
        var screening = stages.Single(row => row.Key == "screening");
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var admin = await db.UserAccounts.SingleAsync(row => row.Email == PostgresFixture.LoginEmail);
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var unit = new OrgUnit { TenantId = _fixture.Login.Id, Code = $"IR-{suffix}", Name = $"Unidad {suffix}" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"IR-{suffix}-P",
            Title = $"Puesto {suffix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Plantilla {suffix}",
            Purpose = "Sostener el servicio",
            Description = "Responsable de una parte concreta del servicio.",
            SalaryMin = 30000m,
            SalaryMax = 45000m,
            Version = 1,
        };
        db.JobTemplates.Add(template);

        var request = new HeadcountRequest
        {
            TenantId = _fixture.Login.Id,
            Kind = RequestKind.New,
            UnitId = unit.Id,
            TemplateId = template.Id,
            PositionId = position.Id,
            Headcount = 1,
            Justification = "La plaza quedó vacante y sostiene una parte concreta del servicio.",
            BudgetMonthly = 38000m,
            FundingSource = "Presupuesto de operación",
            RequesterId = admin.Id,
        };
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();

        var vacancy = new Vacancy
        {
            TenantId = _fixture.Login.Id,
            RequestId = request.Id,
            TemplateId = template.Id,
            TemplateVersion = template.Version,
            TemplateSnapshot = VacancySnapshot.Empty,
            UnitId = unit.Id,
            PositionId = position.Id,
            Openings = 1,
        };
        db.Vacancies.Add(vacancy);

        var candidate = new Candidate { TenantId = _fixture.Login.Id, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register($"Resultado {suffix}", $"result-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = _fixture.Login.Id,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = received.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);

        var stage = new InterviewStage
        {
            TenantId = _fixture.Login.Id,
            TemplateId = template.Id,
            Key = $"interview-{suffix}",
            Name = "Entrevista técnica",
            Position = 1,
            EvaluatorLevel = 1,
            Required = true,
            CreatedAt = _fixture.Clock.UtcNow,
        };
        db.InterviewStages.Add(stage);
        await db.SaveChangesAsync();

        var interview = new Interview
        {
            TenantId = _fixture.Login.Id,
            ApplicationId = application.Id,
            StageId = stage.Id,
            StageName = stage.Name,
            ScheduledAt = _fixture.Clock.UtcNow.AddDays(2),
            DurationMin = 45,
            Mode = InterviewMode.Video,
            Location = "https://meet.example.test/result",
            CreatedBy = admin.Id,
        };
        db.Interviews.Add(interview);
        db.InterviewPanels.Add(new InterviewPanel
        {
            TenantId = _fixture.Login.Id,
            InterviewId = interview.Id,
            UserId = admin.Id,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(application.Id, interview.Id, screening.Id, admin.Id);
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

    private sealed record Seed(Guid ApplicationId, Guid InterviewId, Guid ScreeningStageId, Guid InterviewerId);

    private sealed record AgendaBody(
        Guid Id, string? Stage, string? Result, List<string> Panel);

    private sealed record TokenBody(string AccessToken);
}
