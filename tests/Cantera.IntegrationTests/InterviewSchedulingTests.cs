using Cantera.Application.Abstractions;
using Cantera.Application.Interviews;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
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
/// T-077, ITV-01 and ITV-02. Scheduling with two interviewers creates the panel; a slot that overlaps
/// any member returns INTERVIEW_CONFLICT with the slot and writes nothing; the list returns the
/// interviews ordered.
/// </summary>
public sealed class InterviewSchedulingTests : IClassFixture<PostgresFixture>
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

    public InterviewSchedulingTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Scheduling_creates_the_panel_and_an_overlap_is_refused()
    {
        var seed = await SeedAsync("schedule");

        await using var db = _fixture.CreateContext();

        var first = await Handler(db, seed.ActorId).ScheduleAsync(
            seed.ApplicationId,
            new ScheduleInterviewCommand(
                new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero),
                45,
                "video",
                "https://meet.example.test/abc",
                [seed.ActorId, seed.SecondId]),
            CancellationToken.None);

        Assert.Equal(2, first.Panel.Count);
        Assert.Equal("video", first.Mode);

        var conflict = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(db, seed.ActorId).ScheduleAsync(
                seed.ApplicationId,
                new ScheduleInterviewCommand(
                    new DateTimeOffset(2026, 12, 10, 10, 15, 0, TimeSpan.Zero),
                    30,
                    "phone",
                    null,
                    [seed.SecondId]),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.InterviewConflict, conflict.Code);
        Assert.Contains("10:00", conflict.Message);

        await using (var read = _fixture.CreateContext())
        {
            await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);
            Assert.Equal(1, await read.Interviews.CountAsync(row => row.ApplicationId == seed.ApplicationId));
            await transaction.CommitAsync();
        }

        var second = await Handler(db, seed.ActorId).ScheduleAsync(
            seed.ApplicationId,
            new ScheduleInterviewCommand(
                new DateTimeOffset(2026, 12, 10, 11, 30, 0, TimeSpan.Zero),
                45,
                "in_person",
                "Sala 2",
                [seed.ActorId]),
            CancellationToken.None);

        Assert.Single(second.Panel);

        var list = await Handler(db, seed.ActorId).ListAsync(seed.ApplicationId, CancellationToken.None);
        Assert.Equal(2, list.Count);
        Assert.True(list[0].ScheduledAt < list[1].ScheduledAt);
    }

    [Fact]
    public async Task A_panel_without_interviewers_is_refused()
    {
        var seed = await SeedAsync("empty");

        await using var db = _fixture.CreateContext();

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(db, seed.ActorId).ScheduleAsync(
                seed.ApplicationId,
                new ScheduleInterviewCommand(
                    new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero),
                    45,
                    "phone",
                    null,
                    []),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.ValidationFailed, refusal.Code);
        Assert.Equal("panel", refusal.Field);
    }

    [Fact]
    public async Task The_calendar_file_has_the_slot_and_no_token()
    {
        var seed = await SeedAsync("ics");
        await using var db = _fixture.CreateContext();
        var handler = Handler(db, seed.ActorId);

        var interview = await handler.ScheduleAsync(
            seed.ApplicationId,
            new ScheduleInterviewCommand(
                new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero),
                45,
                "video",
                "https://meet.example.test/ics",
                [seed.ActorId]),
            CancellationToken.None);

        var file = await handler.IcsAsync(interview.Id, CancellationToken.None);

        Assert.EndsWith(".ics", file.FileName, StringComparison.Ordinal);
        Assert.Contains("BEGIN:VCALENDAR", file.Content, StringComparison.Ordinal);
        Assert.Contains("DTSTART:20261218T100000Z", file.Content, StringComparison.Ordinal);
        Assert.Contains("DTEND:20261218T104500Z", file.Content, StringComparison.Ordinal);
        Assert.Contains("LOCATION:https://meet.example.test/ics", file.Content, StringComparison.Ordinal);
        Assert.Contains("SUMMARY:Entrevista · Persona Agendada", file.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJ", file.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_agenda_lists_the_scheduled_interview_with_its_panel()
    {
        var seed = await SeedAsync("agenda");
        await using var db = _fixture.CreateContext();
        var handler = Handler(db, seed.ActorId);

        var interview = await handler.ScheduleAsync(
            seed.ApplicationId,
            new ScheduleInterviewCommand(
                new DateTimeOffset(2026, 12, 19, 9, 30, 0, TimeSpan.Zero),
                45,
                "phone",
                null,
                [seed.ActorId, seed.SecondId]),
            CancellationToken.None);

        var agenda = await handler.AgendaAsync(null, null, null, false, CancellationToken.None);

        var entry = Assert.Single(agenda, row => row.Id == interview.Id);
        Assert.Equal("Persona Agendada", entry.CandidateName);
        Assert.Equal(2, entry.PanelCount);
        Assert.Equal("Puesto de prueba", entry.VacancyTitle);

        var interviewers = await handler.ListInterviewersAsync(CancellationToken.None);
        Assert.Contains(interviewers, person => person.UserId == seed.ActorId);
        Assert.Contains(interviewers, person => person.UserId == seed.SecondId);

        var competencies = await handler.ListCompetenciesAsync(CancellationToken.None);
        Assert.Equal(5, competencies.Count);
        Assert.Equal(1m, competencies.Sum(competency => competency.Weight));
    }

    private InterviewHandlers Handler(CanteraDbContext db, Guid actorId)
    {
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
            Email = $"entrevistador-{Guid.NewGuid():N}@example.test",
            FullName = "Segundo Entrevistador",
        };
        db.UserAccounts.Add(second);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"IS-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"IS-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
        candidate.Register("Persona Agendada", $"scheduled-{Guid.NewGuid():N}@example.test", phone: null);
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
