using System.Text.Json.Nodes;
using Cantera.Application.Questionnaires;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Org;
using Cantera.Domain.Questionnaires;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Questionnaires;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-065, SCR-04 and SCR-05. A vacancy without its own link answers the active job questionnaire of
/// its template; attaching fixes the versions, and editing the job questionnaire afterwards writes a
/// new version without moving the questions the vacancy already asks.
/// </summary>
public sealed class VacancyQuestionnaireTests : IClassFixture<PostgresFixture>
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

    public VacancyQuestionnaireTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_vacancy_without_its_own_link_answers_the_questionnaires_of_its_template()
    {
        var seed = await SeedAsync("inherit");

        await using var db = _fixture.CreateContext();
        var general = await Questionnaires(db).CreateAsync(GeneralCommand(), CancellationToken.None);
        var job = await Questionnaires(db).CreateAsync(JobCommand(seed.TemplateId, "licencia"), CancellationToken.None);

        var view = await VacancyQuestionnaires(db).ReadAsync(seed.VacancyId, CancellationToken.None);

        Assert.NotNull(view.General);
        Assert.True(view.General.Inherited);
        Assert.Equal(general.Id, view.General.QuestionnaireId);

        Assert.NotNull(view.Job);
        Assert.True(view.Job.Inherited);
        Assert.Equal(job.Id, view.Job.QuestionnaireId);

        Assert.Contains(view.Questions, question => question.Code == "auto" && question.Scope == "general");
        Assert.Contains(view.Questions, question => question.Code == "licencia" && question.Scope == "job");
    }

    [Fact]
    public async Task Attaching_fixes_the_version_and_editing_later_does_not_move_it()
    {
        var seed = await SeedAsync("attach");

        await using var db = _fixture.CreateContext();
        var general = await Questionnaires(db).CreateAsync(GeneralCommand(), CancellationToken.None);
        var job = await Questionnaires(db).CreateAsync(JobCommand(seed.TemplateId, "licencia"), CancellationToken.None);

        var attached = await VacancyQuestionnaires(db).AttachAsync(
            seed.VacancyId, general.Id, job.Id, CancellationToken.None);

        Assert.NotNull(attached.Job);
        Assert.False(attached.Job.Inherited);
        Assert.Equal(1, attached.Job.Version);
        Assert.Contains(attached.Questions, question => question.Code == "licencia");

        var revised = await Questionnaires(db).ReplaceAsync(
            job.Id, JobCommand(seed.TemplateId, "licencia_nueva"), CancellationToken.None);

        Assert.Equal(2, revised.Version);
        Assert.NotEqual(job.Id, revised.Id);

        var read = await VacancyQuestionnaires(db).ReadAsync(seed.VacancyId, CancellationToken.None);
        Assert.NotNull(read.Job);
        Assert.Equal(job.Id, read.Job.QuestionnaireId);
        Assert.Equal(1, read.Job.Version);
        Assert.Contains(read.Questions, question => question.Code == "licencia");
        Assert.DoesNotContain(read.Questions, question => question.Code == "licencia_nueva");

        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);
        var link = await db.VacancyQuestionnaires.AsNoTracking()
            .SingleAsync(row => row.VacancyId == seed.VacancyId && row.QuestionnaireId == job.Id);
        Assert.Equal(1, link.QuestionnaireVersion);
        await transaction.CommitAsync();
    }

    private static QuestionnaireCommand GeneralCommand() => new(
        "Cuestionario general",
        QuestionnaireScope.General,
        null,
        [
            new QuestionCommand("auto", 1, QuestionKind.YesNo, "¿Tienes auto propio?", null, true, false, false, new JsonArray(), null, null),
            new QuestionCommand(
                "licencia_auto", 2, QuestionKind.Text, "¿Qué licencia de auto tienes?", null, false, false, false,
                new JsonArray(), null, new ConditionCommand("auto", ConditionOperator.Equals, JsonValue.Create(true))),
        ]);

    private static QuestionnaireCommand JobCommand(Guid templateId, string code) => new(
        "Cuestionario del puesto",
        QuestionnaireScope.Job,
        templateId,
        [
            new QuestionCommand(code, 1, QuestionKind.Text, "¿Qué licencia de conducir tienes?", null, true, false, false, new JsonArray(), null, null),
        ]);

    private EfQuestionnaireDirectory Questionnaires(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new EfQuestionnaireDirectory(db, tenant);
    }

    private EfVacancyQuestionnaireDirectory VacancyQuestionnaires(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new EfVacancyQuestionnaireDirectory(db, tenant);
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"VQ-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"VQ-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(vacancy.Id, template.Id);
    }

    private sealed record Seed(Guid VacancyId, Guid TemplateId);
}
