using Cantera.Application.Offers;
using Cantera.Application.Pipeline;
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
/// T-110, PIP-04 and PIP-05. The stage list is editable — name, order and SLA — and the pipeline
/// card counts the business days past the target, the same number the SLA report will read.
/// </summary>
public sealed class StageSlaTests : IClassFixture<PostgresFixture>
{
    private static readonly VacancySnapshot Snapshot = new(
        "Puesto de SLA",
        "Sostener el servicio",
        "Responsable de una parte concreta del servicio.",
        30000m,
        45000m,
        1,
        ["Una responsabilidad"],
        [new VacancySkill("Inglés", false)],
        ["Identificación oficial"],
        "Puesto de SLA",
        "Unidad de SLA");

    private readonly PostgresFixture _fixture;

    public StageSlaTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_stage_list_edits_name_sla_and_order()
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Globex.Id);
        await using var db = _fixture.CreateContext();
        var directory = new EfStageDirectory(db, tenant);

        var before = await directory.ListAsync(CancellationToken.None);
        var offer = before.Single(stage => stage.Key == "offer");

        var updated = await directory.UpdateAsync(
            offer.Id,
            new StagePatch("Oferta revisada", 6, 3),
            CancellationToken.None);

        Assert.Equal("Oferta revisada", updated.Name);
        Assert.Equal((short)3, updated.SlaDays);
        Assert.Equal((short)6, updated.Position);

        var after = await directory.ListAsync(CancellationToken.None);
        Assert.Equal(Enumerable.Range(1, after.Count).Select(position => (short)position), after.Select(stage => stage.Position));
        Assert.Equal("Oferta revisada", after.Single(stage => stage.Id == offer.Id).Name);
    }

    [Fact]
    public async Task An_application_past_its_sla_is_flagged_with_the_days_exceeded()
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Globex.Id);
        var past = _fixture.Clock.UtcNow.AddDays(-10);
        var (vacancyId, screeningId) = await SeedAsync(past);

        await using var db = _fixture.CreateContext();
        var stages = new EfStageDirectory(db, tenant);
        await stages.UpdateAsync(screeningId, new StagePatch(null, null, 1), CancellationToken.None);

        var pipeline = await new EfVacancyPipelineDirectory(db, tenant, _fixture.Clock)
            .ReadAsync(vacancyId, CancellationToken.None);

        var card = Assert.Single(pipeline.Stages.Single(stage => stage.Key == "screening").Cards);
        var expected = BusinessDays.Between(DateOnly.FromDateTime(past.UtcDateTime), DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime)) - 1;

        Assert.True(card.Overdue);
        Assert.Equal(expected, card.OverdueDays);
        Assert.Equal(1, pipeline.OverdueCount);
    }

    private async Task<(Guid VacancyId, Guid ScreeningStageId)> SeedAsync(DateTimeOffset since)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Globex.Id);

        var tenantId = _fixture.Globex.Id;
        var actor = await db.UserAccounts.FirstAsync(row => row.TenantId == tenantId);
        var received = await db.PipelineStages.SingleAsync(row => row.Key == "received");
        var screening = await db.PipelineStages.SingleAsync(row => row.Key == "screening");
        var channel = await db.PublicationChannels.FirstAsync(row => row.TenantId == tenantId);

        var unit = new OrgUnit { TenantId = tenantId, Code = $"SL-{Guid.NewGuid():N}"[..12], Name = "Unidad de SLA" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = tenantId,
            UnitId = unit.Id,
            Code = $"SL-{Guid.NewGuid():N}"[..16],
            Title = "Puesto de SLA",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = tenantId,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = "Plantilla de SLA",
            Purpose = "Sostener el servicio",
            Description = "Responsable de una parte concreta del servicio.",
            SalaryMin = 30000m,
            SalaryMax = 45000m,
            Version = 1,
        };
        db.JobTemplates.Add(template);
        await db.SaveChangesAsync();

        var request = new HeadcountRequest
        {
            TenantId = tenantId,
            Kind = RequestKind.New,
            UnitId = unit.Id,
            TemplateId = template.Id,
            PositionId = position.Id,
            Headcount = 1,
            Justification = "La plaza quedó vacante y sostiene una parte concreta del servicio.",
            BudgetMonthly = 38000m,
            FundingSource = "Presupuesto de operación",
            RequesterId = actor.Id,
            Status = RequestStatus.Approved,
        };
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();

        var vacancy = new Vacancy
        {
            TenantId = tenantId,
            RequestId = request.Id,
            TemplateId = template.Id,
            TemplateVersion = template.Version,
            TemplateSnapshot = Snapshot,
            UnitId = unit.Id,
            PositionId = position.Id,
            Openings = 1,
        };
        db.Vacancies.Add(vacancy);

        var candidate = new Candidate { TenantId = tenantId, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register("Persona Tarde", $"late-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = tenantId,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = received.Id,
            SourceChannelId = channel.Id,
        };
        application.MoveTo(screening.Id, since);

        db.Applications.Add(application);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (vacancy.Id, screening.Id);
    }
}
