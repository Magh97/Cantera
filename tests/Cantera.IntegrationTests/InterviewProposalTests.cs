using Cantera.Application.Abstractions;
using Cantera.Application.Interviews;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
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
/// V2-057. A date is proposed, superseded by a newer one, accepted (which moves the interview) or
/// rejected with a reason (which keeps it); the proposer cannot answer their own proposal.
/// </summary>
public sealed class InterviewProposalTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public InterviewProposalTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_date_is_proposed_superseded_accepted_and_rejected()
    {
        var responder = await _fixture.CreateUserAsync(
            $"proposal-response-{Guid.NewGuid():N}@login.test", "Cantera.2026!");
        var seed = await SeedAsync(responder.Id);

        await using var db = _fixture.CreateContext();
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(1));

        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Login.Id);
        var handler = new InterviewHandlers(
            new EfInterviewDirectory(db, tenant, _fixture.Clock, new EfNotifier(db, tenant)),
            new Actor(seed.ActorId));

        var first = await handler.ProposeAsync(
            seed.InterviewId, seed.NextAt.AddDays(1), "Primera opción", CancellationToken.None);
        Assert.Equal("pending", first.Status);

        var second = await handler.ProposeAsync(
            seed.InterviewId, seed.NextAt.AddDays(2), "Segunda opción", CancellationToken.None);
        Assert.Equal("pending", second.Status);

        var list = await handler.ProposalsAsync(seed.InterviewId, CancellationToken.None);
        Assert.Equal(2, list.Count);
        Assert.Single(list, row => row.Status == "superseded");

        await using var secondDb = _fixture.CreateContext();
        var secondTenant = new CurrentTenant();
        secondTenant.Bind(_fixture.Login.Id);
        var other = new InterviewHandlers(
            new EfInterviewDirectory(secondDb, secondTenant, _fixture.Clock, new EfNotifier(secondDb, secondTenant)),
            new Actor(seed.ResponderId));

        var own = await Assert.ThrowsAsync<DomainException>(() =>
            handler.RespondAsync(second.Id, "accepted", null, CancellationToken.None));
        Assert.Equal(ErrorCodes.Forbidden, own.Code);

        var accepted = await other.RespondAsync(second.Id, "accepted", null, CancellationToken.None);
        Assert.Equal("accepted", accepted.Status);

        await using (var read = _fixture.CreateContext())
        {
            await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Login.Id);
            var interview = await read.Interviews.AsNoTracking().SingleAsync(row => row.Id == seed.InterviewId);
            Assert.Equal(seed.NextAt.AddDays(2), interview.ScheduledAt);

            var acceptedNotices = await read.NotificationLog.AsNoTracking()
                .Where(row => row.SubjectRef == second.Id)
                .Select(row => row.TemplateKey)
                .ToListAsync();
            Assert.Contains("interview.proposal.accepted", acceptedNotices);

            var acceptedInApp = await read.InAppNotifications.AsNoTracking()
                .Where(row => row.SubjectRef == second.Id)
                .Select(row => row.TemplateKey)
                .ToListAsync();
            Assert.Contains("interview.proposal.proposed", acceptedInApp);

            await transaction.CommitAsync();
        }

        var rejectedProposal = await handler.ProposeAsync(
            seed.InterviewId, seed.NextAt.AddDays(3), "Otra opción", CancellationToken.None);

        var shortReason = await Assert.ThrowsAsync<DomainException>(() =>
            other.RespondAsync(rejectedProposal.Id, "rejected", "corto", CancellationToken.None));
        Assert.Equal("reason", shortReason.Field);

        var rejected = await other.RespondAsync(
            rejectedProposal.Id, "rejected", "La agenda ya no permite ese día.", CancellationToken.None);
        Assert.Equal("rejected", rejected.Status);

        await using var after = _fixture.CreateContext();
        await using var afterTransaction = await after.BeginTenantTransactionAsync(_fixture.Login.Id);
        var kept = await after.Interviews.AsNoTracking().SingleAsync(row => row.Id == seed.InterviewId);
        Assert.Equal(seed.NextAt.AddDays(2), kept.ScheduledAt);

        var rejectedNotices = await after.NotificationLog.AsNoTracking()
            .Where(row => row.SubjectRef == rejectedProposal.Id)
            .Select(row => row.TemplateKey)
            .ToListAsync();
        Assert.Contains("interview.proposal.rejected", rejectedNotices);

        var rejectedInApp = await after.InAppNotifications.AsNoTracking()
            .Where(row => row.SubjectRef == rejectedProposal.Id)
            .Select(row => row.TemplateKey)
            .ToListAsync();
        Assert.Contains("interview.proposal.proposed", rejectedInApp);

        await afterTransaction.CommitAsync();
    }

    private async Task<Seed> SeedAsync(Guid responderId)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var actor = await db.UserAccounts.FirstAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var unit = new OrgUnit { TenantId = _fixture.Login.Id, Code = $"IP-{suffix}", Name = $"Unidad {suffix}" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"IP-{suffix}-P",
            Title = $"Puesto {suffix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Plantilla {suffix}",
            Purpose = "Sostener el servicio",
            Description = "Responsable de una parte concreta del servicio.",
            SalaryMin = 30000m,
            SalaryMax = 45000m,
            Version = 1,
        };
        db.JobTemplates.Add(template);

        var request = new HeadcountRequest
        {
            TenantId = _fixture.Login.Id,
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
            TenantId = _fixture.Login.Id,
            RequestId = request.Id,
            TemplateId = template.Id,
            TemplateVersion = template.Version,
            TemplateSnapshot = VacancySnapshot.Empty,
            UnitId = unit.Id,
            PositionId = position.Id,
            Openings = 1,
        };
        db.Vacancies.Add(vacancy);

        var candidate = new Candidate { TenantId = _fixture.Login.Id, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register($"Propuesta {suffix}", $"proposal-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = _fixture.Login.Id,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = stage.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);

        var raw = _fixture.Clock.UtcNow.AddDays(3);
        var nextAt = new DateTimeOffset(
            raw.UtcTicks - (raw.UtcTicks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);
        var interview = new Interview
        {
            TenantId = _fixture.Login.Id,
            ApplicationId = application.Id,
            ScheduledAt = nextAt,
            DurationMin = 45,
            Mode = InterviewMode.Video,
            Location = "https://meet.example.test/sala",
            CreatedBy = actor.Id,
        };
        db.Interviews.Add(interview);
        db.InterviewPanels.AddRange(
            new InterviewPanel
            {
                TenantId = _fixture.Login.Id,
                InterviewId = interview.Id,
                UserId = actor.Id,
            },
            new InterviewPanel
            {
                TenantId = _fixture.Login.Id,
                InterviewId = interview.Id,
                UserId = responderId,
            });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(interview.Id, actor.Id, responderId, nextAt);
    }

    private sealed record Seed(Guid InterviewId, Guid ActorId, Guid ResponderId, DateTimeOffset NextAt);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => null;

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
