using System.Text.Json.Nodes;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Interviews;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-076, ITV-01, ITV-03 and ITV-04. The five weights sum to one, feedback keeps a version per
/// interviewer and its scores travel through jsonb, and a panel cannot list the same interviewer
/// twice.
/// </summary>
public sealed class InterviewPersistenceTests : IClassFixture<PostgresFixture>
{
    private static readonly VacancySnapshot Snapshot = new(
        "Puesto de prueba",
        "Sostener el servicio",
        "Responsable de una parte concreta del servicio.",
        30000m,
        45000m,
        1,
        ["Una responsabilidad"],
        [new VacancySkill("Inglés", false)],
        ["Identificación oficial"],
        "Puesto de prueba",
        "Unidad de prueba");

    private readonly PostgresFixture _fixture;

    public InterviewPersistenceTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_five_competencies_weigh_one()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var competencies = await db.Competencies.AsNoTracking().ToListAsync();

        Assert.Equal(5, competencies.Count);
        Assert.Equal(1.000m, competencies.Sum(competency => competency.Weight));
        Assert.Equal(5, competencies.Select(competency => competency.Position).Distinct().Count());

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task Feedback_scores_round_trip_and_a_version_is_unique()
    {
        var seed = await SeedAsync("feedback");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var interview = new Interview
        {
            TenantId = _fixture.Acme.Id,
            ApplicationId = seed.ApplicationId,
            ScheduledAt = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero),
            DurationMin = 45,
            Mode = InterviewMode.Video,
            Location = "https://meet.example.test/abc",
            CreatedBy = seed.ActorId,
        };

        db.Interviews.Add(interview);
        db.InterviewPanels.Add(new InterviewPanel
        {
            TenantId = _fixture.Acme.Id,
            InterviewId = interview.Id,
            UserId = seed.ActorId,
        });
        await db.SaveChangesAsync();

        db.InterviewFeedbacks.Add(new InterviewFeedback
        {
            TenantId = _fixture.Acme.Id,
            InterviewId = interview.Id,
            InterviewerId = seed.ActorId,
            Version = 1,
            Scores = new JsonObject
            {
                ["technical"] = 5,
                ["problem_solving"] = 4,
                ["communication"] = 3,
                ["collaboration"] = 2,
                ["ownership"] = 1,
            },
            WeightedScore = 3.50m,
            Recommendation = Recommendation.Hire,
            Comment = "Sólido en lo técnico, reservado en equipo.",
        });
        await db.SaveChangesAsync();

        db.InterviewFeedbacks.Add(new InterviewFeedback
        {
            TenantId = _fixture.Acme.Id,
            InterviewId = interview.Id,
            InterviewerId = seed.ActorId,
            Version = 1,
            Scores = new JsonObject { ["technical"] = 1 },
            Recommendation = Recommendation.NoHire,
        });

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);

        db.ChangeTracker.Clear();

        var stored = await db.InterviewFeedbacks.AsNoTracking().SingleAsync();
        Assert.Equal(5, stored.Scores["technical"]!.GetValue<int>());
        Assert.Equal(3.50m, stored.WeightedScore);
        Assert.Equal(Recommendation.Hire, stored.Recommendation);
    }

    [Fact]
    public async Task An_interviewer_appears_once_in_a_panel()
    {
        var seed = await SeedAsync("panel");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var interview = new Interview
        {
            TenantId = _fixture.Acme.Id,
            ApplicationId = seed.ApplicationId,
            ScheduledAt = new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero),
            CreatedBy = seed.ActorId,
        };
        db.Interviews.Add(interview);
        await db.SaveChangesAsync();

        db.InterviewPanels.Add(new InterviewPanel
        {
            TenantId = _fixture.Acme.Id,
            InterviewId = interview.Id,
            UserId = seed.ActorId,
        });
        await db.SaveChangesAsync();

        db.ChangeTracker.Clear();

        db.InterviewPanels.Add(new InterviewPanel
        {
            TenantId = _fixture.Acme.Id,
            InterviewId = interview.Id,
            UserId = seed.ActorId,
        });

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"IV-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"IV-{prefix}-P-{Guid.NewGuid():N}"[..20],
            Title = $"Puesto {prefix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Plantilla {prefix}",
            Purpose = "Sostener el servicio",
            Description = "Responsable de una parte concreta del servicio.",
            SalaryMin = 30000m,
            SalaryMax = 45000m,
            Version = 1,
        };
        db.JobTemplates.Add(template);

        var request = new HeadcountRequest
        {
            TenantId = _fixture.Acme.Id,
            Kind = RequestKind.New,
            UnitId = unit.Id,
            TemplateId = template.Id,
            PositionId = position.Id,
            Headcount = 1,
            Justification = "La plaza quedó vacante y sostiene una parte concreta del servicio.",
            BudgetMonthly = 38000m,
            FundingSource = "Presupuesto de operación",
            RequesterId = actor.Id,
        };
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();

        var vacancy = new Vacancy
        {
            TenantId = _fixture.Acme.Id,
            RequestId = request.Id,
            TemplateId = template.Id,
            TemplateVersion = template.Version,
            TemplateSnapshot = Snapshot,
            UnitId = unit.Id,
            PositionId = position.Id,
            Openings = 1,
        };
        db.Vacancies.Add(vacancy);

        var candidate = new Candidate { TenantId = _fixture.Acme.Id, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register("Persona Entrevistada", $"interview-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(candidate);

        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = _fixture.Acme.Id,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = stage.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(application.Id, actor.Id);
    }

    private sealed record Seed(Guid ApplicationId, Guid ActorId);
}
