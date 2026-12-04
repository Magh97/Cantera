using System.Text.Json.Nodes;
using Cantera.Application.Questionnaires;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Questionnaires;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Questionnaires;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-066, SCR-06 and SCR-07. A knockout answer fails the screening; a red flag leaves the result
/// alone and marks the application; a hidden question is not persisted; a required visible question
/// without an answer is refused before a decision is written.
/// </summary>
public sealed class ScreeningCaptureTests : IClassFixture<PostgresFixture>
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

    public ScreeningCaptureTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_knockout_fails_the_screening_and_a_hidden_answer_is_not_persisted()
    {
        var seed = await SeedAsync("knockout");
        var general = await Questionnaires(seed).CreateAsync(Command(), CancellationToken.None);

        await using var db = _fixture.CreateContext();
        var directory = Directory(db);

        await directory.AttachAsync(seed.VacancyId, general.Id, null, CancellationToken.None);

        var result = await directory.ScreenAsync(
            seed.ApplicationId,
            new ScreenApplicationCommand(
                [
                    Answer("auto", false),
                    Answer("licencia", "A"),
                    Answer("licencia_vigente", false),
                    Answer("disponibilidad", true),
                ],
                null),
            seed.ActorId,
            CancellationToken.None);

        Assert.Equal("failed", result.Result);
        Assert.False(result.NeedsReview);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var application = await read.Applications.AsNoTracking().SingleAsync(row => row.Id == seed.ApplicationId);
        Assert.Equal(ScreeningResult.Failed, application.ScreeningResult);
        Assert.False(application.NeedsReview);

        var decision = await read.ScreeningDecisions.AsNoTracking()
            .OrderByDescending(row => row.DecidedAt)
            .FirstAsync();
        Assert.Equal(ScreeningResult.Failed, decision.Result);

        var codes = decision.Answers.Select(answer => answer!["code"]!.GetValue<string>()).ToList();
        Assert.Contains("auto", codes);
        Assert.Contains("licencia_vigente", codes);
        Assert.DoesNotContain("licencia", codes);

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task A_red_flag_leaves_the_result_and_marks_the_application()
    {
        var seed = await SeedAsync("redflag");
        var general = await Questionnaires(seed).CreateAsync(Command(), CancellationToken.None);

        await using var db = _fixture.CreateContext();
        var directory = Directory(db);

        await directory.AttachAsync(seed.VacancyId, general.Id, null, CancellationToken.None);

        var result = await directory.ScreenAsync(
            seed.ApplicationId,
            new ScreenApplicationCommand(
                [
                    Answer("auto", true),
                    Answer("licencia_vigente", true),
                    Answer("disponibilidad", false),
                ],
                "Revisar la disponibilidad para viajar.",
                ["Confirmar la disponibilidad por teléfono."] ),
            seed.ActorId,
            CancellationToken.None);

        Assert.Equal("passed", result.Result);
        Assert.True(result.NeedsReview);
        Assert.Contains(result.Questions, question => question.Code == "disponibilidad" && question.RedFlagTriggered);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var application = await read.Applications.AsNoTracking().SingleAsync(row => row.Id == seed.ApplicationId);
        Assert.Equal(ScreeningResult.Passed, application.ScreeningResult);
        Assert.True(application.NeedsReview);

        var events = await read.CandidateEvents.AsNoTracking()
            .Where(row => row.CandidateId == seed.CandidateId)
            .OrderBy(row => row.OccurredAt)
            .ToListAsync();

        var screened = Assert.Single(events, row => row.Kind == "screened");
        Assert.Equal(seed.ActorId, screened.ActorId);
        Assert.Equal("Revisar la disponibilidad para viajar.", screened.Payload["summary"]!.GetValue<string>());

        var note = Assert.Single(events, row => row.Kind == "note");
        Assert.Equal(seed.ActorId, note.ActorId);
        Assert.Equal("Confirmar la disponibilidad por teléfono.", note.Payload["text"]!.GetValue<string>());

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task A_required_visible_question_without_an_answer_is_refused()
    {
        var seed = await SeedAsync("missing");
        var general = await Questionnaires(seed).CreateAsync(Command(), CancellationToken.None);

        await using var db = _fixture.CreateContext();
        var directory = Directory(db);

        await directory.AttachAsync(seed.VacancyId, general.Id, null, CancellationToken.None);

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            directory.ScreenAsync(
                seed.ApplicationId,
                new ScreenApplicationCommand(
                    [
                        Answer("auto", true),
                        Answer("licencia_vigente", true),
                    ],
                    null),
                seed.ActorId,
                CancellationToken.None));

        Assert.Equal(ErrorCodes.QuestionAnswerRequired, refusal.Code);
    }

    private static QuestionnaireCommand Command() => new(
        "Cuestionario general",
        QuestionnaireScope.General,
        null,
        [
            new QuestionCommand("auto", 1, QuestionKind.YesNo, "¿Tienes auto propio?", null, true, false, false, new JsonArray(), null, null),
            new QuestionCommand(
                "licencia", 2, QuestionKind.Text, "¿Qué licencia de auto tienes?", null, false, false, false,
                new JsonArray(), null, new ConditionCommand("auto", ConditionOperator.Equals, JsonValue.Create(true))),
            new QuestionCommand(
                "licencia_vigente", 3, QuestionKind.YesNo, "¿Tienes licencia de conducir vigente?", null, true, true, false,
                new JsonArray(), JsonValue.Create(false), null),
            new QuestionCommand(
                "disponibilidad", 4, QuestionKind.YesNo, "¿Puedes viajar entre semana?", null, true, false, true,
                new JsonArray(), JsonValue.Create(false), null),
        ]);

    private static ScreeningAnswer Answer(string code, object value) =>
        new(code, JsonValue.Create(value));

    private EfQuestionnaireDirectory Questionnaires(Seed seed)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new EfQuestionnaireDirectory(_fixture.CreateContext(), tenant);
    }

    private EfVacancyQuestionnaireDirectory Directory(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new EfVacancyQuestionnaireDirectory(db, tenant);
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"SC-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"SC-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
        candidate.Register("Persona Evaluada", $"screen-{Guid.NewGuid():N}@example.test", phone: null);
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

        return new Seed(vacancy.Id, application.Id, actor.Id, candidate.Id);
    }

    private sealed record Seed(Guid VacancyId, Guid ApplicationId, Guid ActorId, Guid CandidateId);
}
