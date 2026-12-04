using System.Text.Json.Nodes;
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
/// T-079, ITV-03. A panel member scores the five competencies; a resubmission is version 2 and the
/// first version stays readable; a non-member cannot score and a score outside 1 to 5 is refused.
/// </summary>
public sealed class InterviewFeedbackTests : IClassFixture<PostgresFixture>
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

    public InterviewFeedbackTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_resubmission_is_version_two_and_the_first_version_stays()
    {
        var seed = await SeedAsync("feedback");
        var handler = Handler(seed.ActorId);
        var interview = await handler.ScheduleAsync(
            seed.ApplicationId,
            new ScheduleInterviewCommand(
                new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero),
                45,
                "phone",
                null,
                [seed.ActorId, seed.SecondId]),
            CancellationToken.None);

        var first = await handler.SubmitFeedbackAsync(
            interview.Id,
            new SubmitFeedbackCommand(Scores(5, 4, 3, 2, 1), "hire", "Sólido en lo técnico."),
            CancellationToken.None);

        Assert.Equal(1, first.Version);
        Assert.Equal("hire", first.Recommendation);
        Assert.Equal(3.50m, first.WeightedScore);

        var second = await handler.SubmitFeedbackAsync(
            interview.Id,
            new SubmitFeedbackCommand(Scores(3, 3, 3, 3, 3), "undecided", "Revisar la referencia."),
            CancellationToken.None);

        Assert.Equal(2, second.Version);
        Assert.Equal(3.00m, second.WeightedScore);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var versions = await read.InterviewFeedbacks.AsNoTracking()
            .Where(row => row.InterviewId == interview.Id)
            .OrderBy(row => row.Version)
            .ToListAsync();

        Assert.Equal(2, versions.Count);
        Assert.Equal(5, versions[0].Scores["technical"]!.GetValue<int>());
        Assert.Equal(3, versions[1].Scores["technical"]!.GetValue<int>());
        Assert.NotEqual(versions[0].Id, versions[1].Id);

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task Only_a_panel_member_scores_and_the_five_values_are_checked()
    {
        var seed = await SeedAsync("guard");
        var handler = Handler(seed.ActorId);
        var interview = await handler.ScheduleAsync(
            seed.ApplicationId,
            new ScheduleInterviewCommand(
                new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero),
                45,
                "phone",
                null,
                [seed.ActorId]),
            CancellationToken.None);

        var outsider = Handler(seed.ThirdId);

        var forbidden = await Assert.ThrowsAsync<DomainException>(() =>
            outsider.SubmitFeedbackAsync(
                interview.Id,
                new SubmitFeedbackCommand(Scores(5, 5, 5, 5, 5), "hire", null),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.Forbidden, forbidden.Code);

        var missing = await Assert.ThrowsAsync<DomainException>(() =>
            handler.SubmitFeedbackAsync(
                interview.Id,
                new SubmitFeedbackCommand(new JsonObject { ["technical"] = 5 }, "hire", null),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.ValidationFailed, missing.Code);

        var outOfRange = await Assert.ThrowsAsync<DomainException>(() =>
            handler.SubmitFeedbackAsync(
                interview.Id,
                new SubmitFeedbackCommand(Scores(6, 4, 3, 2, 1), "hire", null),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.ValidationFailed, outOfRange.Code);
    }

    [Fact]
    public async Task The_panel_average_uses_the_latest_version_of_each_interviewer()
    {
        var seed = await SeedAsync("average");
        var handler = Handler(seed.ActorId);
        var interview = await handler.ScheduleAsync(
            seed.ApplicationId,
            new ScheduleInterviewCommand(
                new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero),
                45,
                "phone",
                null,
                [seed.ActorId, seed.SecondId]),
            CancellationToken.None);

        await handler.SubmitFeedbackAsync(
            interview.Id,
            new SubmitFeedbackCommand(Scores(5, 4, 3, 2, 1), "hire", null),
            CancellationToken.None);

        var second = Handler(seed.SecondId);
        await second.SubmitFeedbackAsync(
            interview.Id,
            new SubmitFeedbackCommand(Scores(4, 4, 4, 4, 4), "hire", null),
            CancellationToken.None);

        var list = await handler.ListAsync(seed.ApplicationId, CancellationToken.None);

        var stored = Assert.Single(list);
        Assert.Equal(3.75m, stored.WeightedScore);
        Assert.Equal(2, stored.Feedback.Count);
    }

    private static JsonObject Scores(int technical, int problem, int communication, int collaboration, int ownership) =>
        new()
        {
            ["technical"] = technical,
            ["problem_solving"] = problem,
            ["communication"] = communication,
            ["collaboration"] = collaboration,
            ["ownership"] = ownership,
        };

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
            Email = $"panel-a-{Guid.NewGuid():N}@example.test",
            FullName = "Panel A",
        };
        var third = new UserAccount
        {
            TenantId = _fixture.Acme.Id,
            Email = $"panel-b-{Guid.NewGuid():N}@example.test",
            FullName = "Panel B",
        };
        db.UserAccounts.AddRange(second, third);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"IF-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"IF-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
        candidate.Register("Persona Calificada", $"scored-{Guid.NewGuid():N}@example.test", phone: null);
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

        return new Seed(application.Id, actor.Id, second.Id, third.Id);
    }

    private sealed record Seed(Guid ApplicationId, Guid ActorId, Guid SecondId, Guid ThirdId);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => null;

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
