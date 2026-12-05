using Cantera.Application.Abstractions;
using Cantera.Application.Interviews;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Domain.Interviews;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Interviews;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-078 and ITV-06. Rescheduling keeps the previous slot and notifies the panel; cancelling needs a
/// reason, keeps its own history row and notifies the same panel; an interview that already ended
/// cannot move again.
/// </summary>
public sealed class InterviewChangeTests : IClassFixture<PostgresFixture>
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

    public InterviewChangeTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Rescheduling_keeps_the_previous_slot_and_cancelling_needs_a_reason()
    {
        var seed = await SeedAsync("change");
        var handler = Handler(seed.ActorId);

        var scheduled = await handler.ScheduleAsync(
            seed.ApplicationId,
            new ScheduleInterviewCommand(
                new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero),
                45,
                "video",
                "https://meet.example.test/abc",
                [seed.ActorId, seed.SecondId]),
            CancellationToken.None);

        var moved = await handler.ChangeAsync(
            scheduled.Id,
            new ChangeInterviewCommand(
                new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero),
                60,
                null,
                null,
                null,
                "El candidato pidió mover la entrevista."),
            CancellationToken.None);

        Assert.Equal(12, moved.ScheduledAt.Hour);
        Assert.Equal(60, moved.DurationMin);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            var history = await db.InterviewHistories.AsNoTracking()
                .SingleAsync(row => row.InterviewId == scheduled.Id && row.Action == InterviewChange.Rescheduled);

            Assert.Equal(10, history.PreviousScheduledAt!.Value.Hour);
            Assert.Equal(45, (int)history.PreviousDurationMin!.Value);
            Assert.Equal(seed.ActorId, history.ChangedBy);

            var queued = await db.NotificationLog.AsNoTracking()
                .Where(row => row.SubjectRef == scheduled.Id)
                .ToListAsync();

            Assert.Contains(queued, row => row.TemplateKey == "interview.scheduled");
            Assert.Equal(2, queued.Count(row => row.TemplateKey == "interview.rescheduled"));

            await transaction.CommitAsync();
        }

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            handler.ChangeAsync(
                scheduled.Id,
                new ChangeInterviewCommand(null, null, null, null, "cancelled", "   "),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.RejectionReasonRequired, refusal.Code);

        var cancelled = await handler.ChangeAsync(
            scheduled.Id,
            new ChangeInterviewCommand(null, null, null, null, "cancelled", "La vacante se cubrió."),
            CancellationToken.None);

        Assert.Equal("cancelled", cancelled.Status);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            var history = await db.InterviewHistories.AsNoTracking()
                .Where(row => row.InterviewId == scheduled.Id)
                .OrderBy(row => row.ChangedAt)
                .ToListAsync();

            Assert.Equal(2, history.Count);
            Assert.Equal(InterviewChange.Cancelled, history[1].Action);
            Assert.Equal("La vacante se cubrió.", history[1].Reason);

            var queued = await db.NotificationLog.AsNoTracking()
                .Where(row => row.SubjectRef == scheduled.Id && row.TemplateKey == "interview.cancelled")
                .ToListAsync();

            Assert.Equal(2, queued.Count);

            await transaction.CommitAsync();
        }

        var closed = await Assert.ThrowsAsync<DomainException>(() =>
            handler.ChangeAsync(
                scheduled.Id,
                new ChangeInterviewCommand(
                    new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero),
                    null, null, null, null, null),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.Conflict, closed.Code);
    }

    private InterviewHandlers Handler(Guid actorId)
    {
        var db = _fixture.CreateContext();
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);

        return new InterviewHandlers(
            new EfInterviewDirectory(db, tenant, _fixture.Clock, new EfNotifier(db, tenant)),
            new Actor(actorId));
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var second = new UserAccount
        {
            TenantId = _fixture.Acme.Id,
            Email = $"panel-{Guid.NewGuid():N}@example.test",
            FullName = "Segundo del Panel",
        };
        db.UserAccounts.Add(second);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"IC-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"IC-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
        candidate.Register("Persona Movida", $"changed-{Guid.NewGuid():N}@example.test", phone: null);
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

        return new Seed(application.Id, actor.Id, second.Id);
    }

    private sealed record Seed(Guid ApplicationId, Guid ActorId, Guid SecondId);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => null;

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
