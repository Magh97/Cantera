using Cantera.Application.Pipeline;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Tenancy;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-051, PIP-01 and JOB-07. One criterion is a birth: a tenant provisioned today has the eight
/// stages, in order, six that advance and two that end. The other is a refusal: the same person
/// cannot apply twice to the same vacancy.
/// </summary>
public sealed class PipelinePersistenceTests : IClassFixture<PostgresFixture>
{
    private static readonly string[] ExpectedNames =
    [
        "Recepción", "Filtro", "Entrevista", "Finalista", "Oferta", "Contratado", "Rechazado", "Retirado",
    ];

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

    public PipelinePersistenceTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_new_tenant_is_born_with_eight_ordered_stages()
    {
        var tenant = new Tenant { Slug = $"pipe-{Guid.NewGuid():N}", LegalName = "Pipeline, S.A. de C.V." };

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(tenant.Id);

            db.Tenants.Add(tenant);
            db.PipelineStages.AddRange(PipelineCatalog.StagesFor(tenant.Id));
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(tenant.Id);

        var stages = await read.PipelineStages.AsNoTracking()
            .OrderBy(stage => stage.Position)
            .ToListAsync();

        Assert.Equal(8, stages.Count);
        Assert.Equal(ExpectedNames, stages.Select(stage => stage.Name));
        Assert.Equal(Enumerable.Range(1, 8).Select(position => (short)position), stages.Select(stage => stage.Position));
        Assert.All(stages.Take(6), stage => Assert.Equal(StageKind.Active, stage.Kind));
        Assert.Equal(StageKind.Rejected, stages[6].Kind);
        Assert.Equal(StageKind.Withdrawn, stages[7].Kind);
        Assert.All(stages, stage => Assert.Equal(5, stage.SlaDays));

        await readTransaction.CommitAsync();
    }

    [Fact]
    public async Task A_stage_position_is_unique_per_tenant()
    {
        var tenant = new Tenant { Slug = $"pipe-{Guid.NewGuid():N}", LegalName = "Pipeline, S.A. de C.V." };

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(tenant.Id);

        db.Tenants.Add(tenant);
        db.PipelineStages.AddRange(PipelineCatalog.StagesFor(tenant.Id));
        await db.SaveChangesAsync();

        db.PipelineStages.Add(new PipelineStage
        {
            TenantId = tenant.Id,
            Key = "extra",
            Name = "Extra",
            Kind = StageKind.Active,
            Position = 1,
        });

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task One_person_cannot_apply_twice_to_the_same_vacancy()
    {
        var seed = await SeedAsync("once");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.Applications.Add(ApplicationFor(seed));
        await db.SaveChangesAsync();

        db.Applications.Add(ApplicationFor(seed));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task An_application_cannot_stand_in_the_stage_it_came_from()
    {
        var seed = await SeedAsync("same");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var application = ApplicationFor(seed);
        db.Applications.Add(application);
        await db.SaveChangesAsync();

        application.PreviousStageId = application.CurrentStageId;

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal("application_move_check", ((PostgresException)failure.InnerException!).ConstraintName);
    }

    private static CandidateApplication ApplicationFor(Seed seed) => new()
    {
        TenantId = seed.TenantId,
        VacancyId = seed.VacancyId,
        CandidateId = seed.CandidateId,
        CurrentStageId = seed.CurrentStageId,
        SourceChannelId = seed.SourceChannelId,
    };

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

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

        var requester = await db.UserAccounts.FirstAsync();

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
            RequesterId = requester.Id,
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

        var stages = await db.PipelineStages.ToListAsync();
        if (stages.Count == 0)
        {
            stages = PipelineCatalog.StagesFor(_fixture.Acme.Id).ToList();
            db.PipelineStages.AddRange(stages);
        }

        var candidate = new Candidate { TenantId = _fixture.Acme.Id, LastActivityAt = DateTimeOffset.UtcNow };
        candidate.Register("Persona de prueba", $"persona-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(candidate);

        var channel = await db.PublicationChannels.FirstAsync();

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(
            _fixture.Acme.Id,
            vacancy.Id,
            candidate.Id,
            stages.Single(stage => stage.Key == "received").Id,
            channel.Id);
    }

    private sealed record Seed(
        Guid TenantId, Guid VacancyId, Guid CandidateId, Guid CurrentStageId, Guid SourceChannelId);
}
