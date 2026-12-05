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
/// T-067, SCR-09 and PIP-07. A rejection without a reason code is refused; with a seeded code the
/// application lands in Rechazado, the transition records from, to, actor, reason and instant, and
/// the candidate timeline says the same.
/// </summary>
public sealed class ApplicationRejectionTests : IClassFixture<PostgresFixture>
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

    public ApplicationRejectionTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Rejecting_needs_a_seeded_reason_and_writes_the_transition()
    {
        var seed = await SeedAsync("reject");

        await using var db = _fixture.CreateContext();

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(db, seed.ActorId).HandleAsync(seed.ApplicationId, "  ", CancellationToken.None));
        Assert.Equal(ErrorCodes.RejectionReasonRequired, refusal.Code);

        var unknown = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(db, seed.ActorId).HandleAsync(seed.ApplicationId, "no-existe", CancellationToken.None));
        Assert.Equal(ErrorCodes.ValidationFailed, unknown.Code);

        var view = await Handler(db, seed.ActorId).HandleAsync(seed.ApplicationId, "no_response", CancellationToken.None);

        Assert.Equal(seed.RejectedStageId, view.StageId);
        Assert.Equal("Rechazado", view.Stage);
        Assert.Equal("no_response", view.ReasonCode);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var application = await read.Applications.AsNoTracking().SingleAsync(row => row.Id == seed.ApplicationId);
        Assert.Equal(seed.RejectedStageId, application.CurrentStageId);
        Assert.Equal(seed.ReceivedStageId, application.PreviousStageId);
        Assert.Equal(ApplicationStatus.Closed, application.Status);

        var transition = await read.StageTransitions.AsNoTracking()
            .SingleAsync(row => row.ApplicationId == seed.ApplicationId);
        Assert.Equal(seed.ReceivedStageId, transition.FromStageId);
        Assert.Equal(seed.RejectedStageId, transition.ToStageId);
        Assert.Equal(seed.ActorId, transition.ActorId);
        Assert.Equal("no_response", transition.ReasonCode);

        var timeline = await read.CandidateEvents.AsNoTracking()
            .SingleAsync(row => row.CandidateId == seed.CandidateId && row.Kind == "rejected");
        Assert.Equal(seed.ActorId, timeline.ActorId);
        Assert.Equal("no_response", timeline.Payload["reasonCode"]!.GetValue<string>());

        var candidate = await read.Candidates.AsNoTracking().SingleAsync(row => row.Id == seed.CandidateId);
        var queued = await read.NotificationLog.AsNoTracking()
            .Where(row => row.SubjectRef == seed.ApplicationId
                && row.TemplateKey.StartsWith("application.rejected."))
            .ToListAsync();
        Assert.Single(queued);
        Assert.Equal(candidate.Email, queued[0].Recipient);

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task Reopening_returns_to_the_previous_stage_and_keeps_the_rejection()
    {
        var seed = await SeedAsync("reopen");
        await using var db = _fixture.CreateContext();

        await Handler(db, seed.ActorId).HandleAsync(seed.ApplicationId, "no_response", CancellationToken.None);

        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        var directory = new EfApplicationDecisionDirectory(
            db, tenant, _fixture.Clock, new EfNotifier(db, tenant));

        var reopened = await new ReopenApplicationHandler(directory, new Actor(seed.ActorId))
            .HandleAsync(seed.ApplicationId, "El candidato pidió reconsideración.", CancellationToken.None);

        Assert.Equal(seed.ReceivedStageId, reopened.StageId);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var application = await read.Applications.AsNoTracking()
            .SingleAsync(row => row.Id == seed.ApplicationId);
        Assert.Equal(seed.ReceivedStageId, application.CurrentStageId);
        Assert.Equal(seed.RejectedStageId, application.PreviousStageId);
        Assert.Equal(ApplicationStatus.Active, application.Status);

        var transitions = await read.StageTransitions.AsNoTracking()
            .Where(row => row.ApplicationId == seed.ApplicationId)
            .ToListAsync();
        Assert.Equal(2, transitions.Count);
        Assert.Contains(transitions, row => row.FromStageId == seed.RejectedStageId && row.ToStageId == seed.ReceivedStageId);

        var reopenedEvent = await read.CandidateEvents.AsNoTracking()
            .SingleAsync(row => row.CandidateId == seed.CandidateId && row.Kind == "reopened");
        Assert.Equal(
            "El candidato pidió reconsideración.",
            reopenedEvent.Payload["reason"]!.GetValue<string>());

        await transaction.CommitAsync();
    }

    private RejectApplicationHandler Handler(CanteraDbContext db, Guid actorId)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);

        return new RejectApplicationHandler(
            new EfApplicationDecisionDirectory(db, tenant, _fixture.Clock, new EfNotifier(db, tenant)),
            new Actor(actorId));
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var received = await db.PipelineStages.OrderBy(stage => stage.Position).FirstAsync();
        var rejected = await db.PipelineStages.SingleAsync(stage => stage.Kind == StageKind.Rejected);
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"RJ-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"RJ-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
        candidate.Register("Persona Rechazada", $"reject-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(candidate);

        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = _fixture.Acme.Id,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = received.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(application.Id, candidate.Id, received.Id, rejected.Id, actor.Id);
    }

    private sealed record Seed(
        Guid ApplicationId, Guid CandidateId, Guid ReceivedStageId, Guid RejectedStageId, Guid ActorId);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => null;

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
