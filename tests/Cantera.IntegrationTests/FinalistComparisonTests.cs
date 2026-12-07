using System.Text.Json.Nodes;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Interviews;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Pipeline;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-082 and ITV-07. The comparison reads the applications standing in Finalista, not the whole
/// vacancy; it carries the screening result, the weighted panel score from the latest version of each
/// interviewer, the days in stage, the source and the interview count.
/// </summary>
public sealed class FinalistComparisonTests : IClassFixture<PostgresFixture>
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

    public FinalistComparisonTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Only_finalists_are_compared_with_their_latest_weighted_score()
    {
        var seed = await SeedAsync("finalists");

        await using var db = _fixture.CreateContext();
        var comparison = await new EfVacancyPipelineDirectory(db, Tenant(), _fixture.Clock)
            .FinalistsAsync(seed.VacancyId, CancellationToken.None);

        Assert.Equal("Puesto de prueba", comparison.VacancyTitle);
        Assert.Equal(2, comparison.FinalistCount);
        Assert.Equal(2, comparison.Finalists.Count);

        var first = comparison.Finalists[0];
        Assert.Equal(seed.FirstApplicationId, first.ApplicationId);
        Assert.Equal("Persona Primera", first.CandidateName);
        Assert.Equal("passed", first.ScreeningResult);
        Assert.Equal(3.50m, first.WeightedScore);
        Assert.Equal(1, first.InterviewCount);
        Assert.Equal(seed.ChannelName, first.SourceChannelName);

        var second = comparison.Finalists[1];
        Assert.Equal(seed.SecondApplicationId, second.ApplicationId);
        Assert.Equal("Persona Segunda", second.CandidateName);
        Assert.Null(second.WeightedScore);
        Assert.Equal(1, second.InterviewCount);

        Assert.DoesNotContain(comparison.Finalists, column => column.ApplicationId == seed.ScreeningApplicationId);
    }

    [Fact]
    public async Task A_comparison_belongs_to_its_tenant()
    {
        var seed = await SeedAsync("isolation");

        await using var db = _fixture.CreateContext();
        var other = new CurrentTenant();
        other.Bind(_fixture.Login.Id);

        var directory = new EfVacancyPipelineDirectory(db, other, _fixture.Clock);
        var failure = await Assert.ThrowsAsync<Cantera.Domain.Common.DomainException>(
            () => directory.FinalistsAsync(seed.VacancyId, CancellationToken.None));

        Assert.Equal(Cantera.Domain.Common.ErrorCodes.NotFound, failure.Code);
    }

    private CurrentTenant Tenant()
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return tenant;
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stages = await db.PipelineStages.ToDictionaryAsync(stage => stage.Key);
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var secondInterviewer = new Cantera.Domain.Iam.UserAccount
        {
            TenantId = _fixture.Acme.Id,
            Email = $"compare-{Guid.NewGuid():N}@example.test",
            FullName = "Segundo Comparador",
        };
        db.UserAccounts.Add(secondInterviewer);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"FC-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"FC-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
            Headcount = 3,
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
            Openings = 3,
        };
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync();

        var emails = Guid.NewGuid().ToString("N")[..8];
        var first = Application(db, vacancy.Id, "Persona Primera", $"primera-{emails}@example.test", stages["finalist"].Id, channel.Id);
        first.ScreeningResult = ScreeningResult.Passed;
        var second = Application(db, vacancy.Id, "Persona Segunda", $"segunda-{emails}@example.test", stages["finalist"].Id, channel.Id);
        var screening = Application(db, vacancy.Id, "Persona Tercera", $"tercera-{emails}@example.test", stages["screening"].Id, channel.Id);
        db.Applications.AddRange(first, second, screening);
        await db.SaveChangesAsync();

        var firstInterview = new Interview
        {
            TenantId = _fixture.Acme.Id,
            ApplicationId = first.Id,
            ScheduledAt = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero),
            CreatedBy = actor.Id,
        };
        var secondInterview = new Interview
        {
            TenantId = _fixture.Acme.Id,
            ApplicationId = second.Id,
            ScheduledAt = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero),
            CreatedBy = actor.Id,
        };
        db.Interviews.AddRange(firstInterview, secondInterview);
        await db.SaveChangesAsync();

        db.InterviewFeedbacks.AddRange(
            Feedback(firstInterview.Id, actor.Id, 1, 3.50m),
            Feedback(firstInterview.Id, actor.Id, 2, 4.00m),
            Feedback(firstInterview.Id, secondInterviewer.Id, 1, 3.00m));
        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        return new Seed(vacancy.Id, first.Id, second.Id, screening.Id, channel.Name);
    }

    private CandidateApplication Application(
        CanteraDbContext db, Guid vacancyId, string name, string email, Guid stageId, Guid channelId)
    {
        var candidate = new Candidate { TenantId = _fixture.Acme.Id, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register(name, email, phone: null);
        db.Candidates.Add(candidate);

        return new CandidateApplication
        {
            TenantId = _fixture.Acme.Id,
            VacancyId = vacancyId,
            CandidateId = candidate.Id,
            CurrentStageId = stageId,
            SourceChannelId = channelId,
        };
    }

    private InterviewFeedback Feedback(Guid interviewId, Guid interviewerId, short version, decimal score) =>
        new()
        {
            TenantId = _fixture.Acme.Id,
            InterviewId = interviewId,
            InterviewerId = interviewerId,
            Version = version,
            Scores = new JsonObject { ["technical"] = 5 },
            WeightedScore = score,
            Recommendation = Recommendation.Hire,
        };

    private sealed record Seed(
        Guid VacancyId,
        Guid FirstApplicationId,
        Guid SecondApplicationId,
        Guid ScreeningApplicationId,
        string ChannelName);
}
