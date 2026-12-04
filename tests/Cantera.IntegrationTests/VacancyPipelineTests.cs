using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Pipeline;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-069 and PIP-06. The pipeline groups the vacancy's active applications by stage, gives each card
/// its days in stage and screening result, and its total is exactly the cards it returned; a closed
/// application is not a card.
/// </summary>
public sealed class VacancyPipelineTests : IClassFixture<PostgresFixture>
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

    public VacancyPipelineTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_pipeline_counts_only_active_applications_and_gives_each_its_days()
    {
        var seed = await SeedAsync("pipe");

        await using var db = _fixture.CreateContext();
        var pipeline = await new EfVacancyPipelineDirectory(
            db, Tenant(), _fixture.Clock).ReadAsync(seed.VacancyId, CancellationToken.None);

        Assert.Equal("Puesto de prueba", pipeline.VacancyTitle);
        Assert.Equal(2, pipeline.ActiveCount);
        Assert.Equal(2, pipeline.Stages.Sum(stage => stage.Cards.Count));
        Assert.Equal(8, pipeline.Stages.Count);

        var received = Assert.Single(pipeline.Stages.Single(stage => stage.Key == "received").Cards);
        Assert.Equal("Persona Uno", received.CandidateName);
        Assert.Equal("uno@example.test", received.CandidateEmail);
        Assert.Equal(seed.ChannelName, received.SourceChannelName);
        Assert.True(received.DaysInStage >= 3, $"days={received.DaysInStage}");

        var screening = Assert.Single(pipeline.Stages.Single(stage => stage.Key == "screening").Cards);
        Assert.Equal("Persona Dos", screening.CandidateName);
        Assert.Equal("passed", screening.ScreeningResult);
        Assert.True(screening.NeedsReview);

        Assert.DoesNotContain(
            pipeline.Stages.SelectMany(stage => stage.Cards),
            card => card.CandidateName == "Persona Cerrada");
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

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"PL-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"PL-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
            Openings = 3,
        };
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync();

        var open = NewCandidate(db, "Persona Uno", "uno@example.test");
        var reviewing = NewCandidate(db, "Persona Dos", "dos@example.test");
        var closed = NewCandidate(db, "Persona Cerrada", "cerrada@example.test");
        await db.SaveChangesAsync();

        var first = NewApplication(db, vacancy.Id, open.Id, stages["received"].Id, channel.Id);
        var second = NewApplication(db, vacancy.Id, reviewing.Id, stages["screening"].Id, channel.Id);
        second.ScreeningResult = ScreeningResult.Passed;
        second.NeedsReview = true;
        var third = NewApplication(db, vacancy.Id, closed.Id, stages["rejected"].Id, channel.Id);
        third.Status = ApplicationStatus.Closed;

        db.Applications.AddRange(first, second, third);
        await db.SaveChangesAsync();

        var older = _fixture.Clock.UtcNow.AddDays(-3).AddHours(-1);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"update application set current_since = {older} where id = {first.Id}");

        await transaction.CommitAsync();

        return new Seed(vacancy.Id, channel.Name);
    }

    private Candidate NewCandidate(CanteraDbContext db, string name, string email)
    {
        var candidate = new Candidate { TenantId = _fixture.Acme.Id, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register(name, email, phone: null);
        db.Candidates.Add(candidate);
        return candidate;
    }

    private CandidateApplication NewApplication(
        CanteraDbContext db, Guid vacancyId, Guid candidateId, Guid stageId, Guid channelId) =>
        new()
        {
            TenantId = _fixture.Acme.Id,
            VacancyId = vacancyId,
            CandidateId = candidateId,
            CurrentStageId = stageId,
            SourceChannelId = channelId,
        };

    private sealed record Seed(Guid VacancyId, string ChannelName);
}
