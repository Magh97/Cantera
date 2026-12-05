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
/// T-068, PIP-02 and PIP-03. A move that skips the declared graph is refused and writes no
/// transition; a declared move records from, to, actor and instant; a move to Rechazado demands a
/// seeded reason code.
/// </summary>
public sealed class ApplicationMoveTests : IClassFixture<PostgresFixture>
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

    public ApplicationMoveTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task An_undeclared_move_changes_nothing_and_a_declared_one_writes_the_transition()
    {
        var seed = await SeedAsync("move");

        await using (var db = _fixture.CreateContext())
        {
            var refusal = await Assert.ThrowsAsync<DomainException>(() =>
                Directory(db).MoveAsync(seed.ApplicationId, seed.OfferStageId, null, seed.ActorId, CancellationToken.None));

            Assert.Equal(ErrorCodes.StageTransitionInvalid, refusal.Code);
            Assert.Contains("Filtro", refusal.Message);
        }

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);
            Assert.Equal(0, await db.StageTransitions.CountAsync());
            var unchanged = await db.Applications.AsNoTracking().SingleAsync(row => row.Id == seed.ApplicationId);
            Assert.Equal(seed.ReceivedStageId, unchanged.CurrentStageId);
            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            var moved = await Directory(db).MoveAsync(
                seed.ApplicationId, seed.ScreeningStageId, null, seed.ActorId, CancellationToken.None);

            Assert.Equal("Filtro", moved.Stage);
            Assert.Equal(seed.ScreeningStageId, moved.StageId);
        }

        await using (var db = _fixture.CreateContext())
        {
            var refusal = await Assert.ThrowsAsync<DomainException>(() =>
                Directory(db).MoveAsync(
                    seed.ApplicationId, seed.RejectedStageId, null, seed.ActorId, CancellationToken.None));

            Assert.Equal(ErrorCodes.RejectionReasonRequired, refusal.Code);
        }

        await using (var db = _fixture.CreateContext())
        {
            var rejected = await Directory(db).MoveAsync(
                seed.ApplicationId, seed.RejectedStageId, "no_response", seed.ActorId, CancellationToken.None);

            Assert.Equal("Rechazado", rejected.Stage);
            Assert.Equal("no_response", rejected.ReasonCode);
        }

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var application = await read.Applications.AsNoTracking().SingleAsync(row => row.Id == seed.ApplicationId);
        Assert.Equal(seed.RejectedStageId, application.CurrentStageId);
        Assert.Equal(seed.ScreeningStageId, application.PreviousStageId);
        Assert.Equal(ApplicationStatus.Closed, application.Status);

        var transitions = await read.StageTransitions.AsNoTracking()
            .Where(row => row.ApplicationId == seed.ApplicationId)
            .OrderBy(row => row.OccurredAt)
            .ToListAsync();

        Assert.Equal(2, transitions.Count);
        Assert.Equal(seed.ReceivedStageId, transitions[0].FromStageId);
        Assert.Equal(seed.ScreeningStageId, transitions[0].ToStageId);
        Assert.Equal(seed.ActorId, transitions[0].ActorId);
        Assert.Equal(seed.ScreeningStageId, transitions[1].FromStageId);
        Assert.Equal(seed.RejectedStageId, transitions[1].ToStageId);
        Assert.Equal("no_response", transitions[1].ReasonCode);

        await readTransaction.CommitAsync();
    }

    private EfApplicationDecisionDirectory Directory(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new EfApplicationDecisionDirectory(db, tenant, _fixture.Clock, new EfNotifier(db, tenant));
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
            Code = $"MV-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"MV-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
        candidate.Register("Persona Movida", $"move-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(candidate);

        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = _fixture.Acme.Id,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = stages["received"].Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(
            application.Id,
            stages["received"].Id,
            stages["screening"].Id,
            stages["offer"].Id,
            stages["rejected"].Id,
            actor.Id);
    }

    private sealed record Seed(
        Guid ApplicationId,
        Guid ReceivedStageId,
        Guid ScreeningStageId,
        Guid OfferStageId,
        Guid RejectedStageId,
        Guid ActorId);
}
