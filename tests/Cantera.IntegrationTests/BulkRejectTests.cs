using Cantera.Application.Abstractions;
using Cantera.Application.Pipeline;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Pipeline;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-071 and SCR-11. One reason rejects the whole selection; each application gets its transition;
/// and an application that fails is reported without rolling back the ones that succeeded.
/// </summary>
public sealed class BulkRejectTests : IClassFixture<PostgresFixture>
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

    public BulkRejectTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_selection_is_rejected_with_one_reason_and_three_transitions()
    {
        var seed = await SeedAsync("bulk", 3);

        await using var db = _fixture.CreateContext();
        var result = await Handler(db, seed.ActorId).HandleAsync(
            new BulkRejectCommand(seed.ApplicationIds, "no_response"), CancellationToken.None);

        Assert.Equal(3, result.Rejected);
        Assert.Equal(0, result.Failed);
        Assert.All(result.Rows, row => Assert.True(row.Rejected));

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var transitions = await read.StageTransitions.AsNoTracking()
            .Where(row => seed.ApplicationIds.Contains(row.ApplicationId))
            .ToListAsync();

        Assert.Equal(3, transitions.Count);
        Assert.All(transitions, row => Assert.Equal("no_response", row.ReasonCode));
        Assert.All(transitions, row => Assert.Equal(seed.ActorId, row.ActorId));

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task One_failure_is_reported_and_the_rest_still_reject()
    {
        var seed = await SeedAsync("bulkfail", 3);
        var alreadyRejected = seed.ApplicationIds[0];

        await using (var db = _fixture.CreateContext())
        {
            await Directory(db).RejectAsync(alreadyRejected, "no_show", seed.ActorId, CancellationToken.None);
        }

        await using (var db = _fixture.CreateContext())
        {
            var result = await Handler(db, seed.ActorId).HandleAsync(
                new BulkRejectCommand(seed.ApplicationIds, "no_response"), CancellationToken.None);

            Assert.Equal(2, result.Rejected);
            Assert.Equal(1, result.Failed);

            var failed = Assert.Single(result.Rows, row => !row.Rejected);
            Assert.Equal(alreadyRejected, failed.ApplicationId);
            Assert.Equal(ErrorCodes.StageTransitionInvalid, failed.ErrorCode);
        }

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var rejectedApplications = await read.Applications.AsNoTracking()
            .Where(row => seed.ApplicationIds.Contains(row.Id))
            .ToListAsync();

        Assert.All(rejectedApplications, application => Assert.Equal(ApplicationStatus.Closed, application.Status));

        var transitions = await read.StageTransitions.AsNoTracking()
            .Where(row => seed.ApplicationIds.Contains(row.ApplicationId))
            .ToListAsync();

        Assert.Equal(3, transitions.Count);

        await transaction.CommitAsync();
    }

    private BulkRejectHandler Handler(CanteraDbContext db, Guid actorId) =>
        new(Directory(db), new Actor(actorId));

    private EfApplicationDecisionDirectory Directory(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new EfApplicationDecisionDirectory(db, tenant, _fixture.Clock, new EfNotifier(db, tenant));
    }

    private async Task<Seed> SeedAsync(string prefix, int count)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"BR-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"BR-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
            Headcount = (short)count,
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
            Openings = (short)count,
        };
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync();

        var ids = new List<Guid>();

        for (var index = 0; index < count; index++)
        {
            var candidate = new Candidate { TenantId = _fixture.Acme.Id, LastActivityAt = _fixture.Clock.UtcNow };
            candidate.Register($"Persona {prefix} {index}", $"{prefix}-{index}-{Guid.NewGuid():N}@example.test", phone: null);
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
            ids.Add(application.Id);
        }

        await transaction.CommitAsync();

        return new Seed(ids, actor.Id);
    }

    private sealed record Seed(IReadOnlyList<Guid> ApplicationIds, Guid ActorId);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => null;

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
