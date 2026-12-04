using System.Text.Json.Nodes;
using Cantera.Application.Pipeline;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Questionnaires;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-062, SCR-01, SCR-02, SCR-03 and SCR-06. The tables keep the rules the screening will rely on:
/// one active general questionnaire, a code and an order unique inside it, a condition that cannot
/// point at itself or at a question that does not exist, and a decision that stores its answers and
/// the account that decided.
/// </summary>
public sealed class QuestionnairePersistenceTests : IClassFixture<PostgresFixture>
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

    public QuestionnairePersistenceTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task One_active_general_questionnaire_per_tenant()
    {
        var first = Questionnaire("General 1");
        first.Active = true;
        var second = Questionnaire("General 2");
        second.Active = true;

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.Questionnaires.Add(first);
        await db.SaveChangesAsync();

        db.Questionnaires.Add(second);

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
        Assert.Equal("questionnaire_active_general", ((PostgresException)failure.InnerException!).ConstraintName);
    }

    [Fact]
    public async Task A_code_and_an_order_are_unique_inside_the_questionnaire()
    {
        var questionnaire = Questionnaire("Códigos");
        var question = QuestionOf(questionnaire, "auto", 1);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.Questionnaires.Add(questionnaire);
        db.QuestionnaireQuestions.Add(question);
        await db.SaveChangesAsync();

        db.QuestionnaireQuestions.Add(QuestionOf(questionnaire, "auto", 2));

        var duplicateCode = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal("questionnaire_question_code", ((PostgresException)duplicateCode.InnerException!).ConstraintName);
    }

    [Fact]
    public async Task A_condition_cannot_point_at_its_own_question()
    {
        var questionnaire = Questionnaire("Condición propia");
        var question = QuestionOf(questionnaire, "auto", 1);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.Questionnaires.Add(questionnaire);
        db.QuestionnaireQuestions.Add(question);
        await db.SaveChangesAsync();

        db.QuestionnaireConditions.Add(new QuestionnaireCondition
        {
            TenantId = _fixture.Acme.Id,
            QuestionId = question.Id,
            DependsOnQuestionId = question.Id,
            Operator = ConditionOperator.Equals,
            Value = JsonValue.Create(true),
        });

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal("questionnaire_condition_self_check", ((PostgresException)failure.InnerException!).ConstraintName);
    }

    [Fact]
    public async Task A_condition_cannot_point_at_a_question_that_does_not_exist()
    {
        var questionnaire = Questionnaire("Condición huérfana");
        var question = QuestionOf(questionnaire, "auto", 1);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.Questionnaires.Add(questionnaire);
        db.QuestionnaireQuestions.Add(question);
        await db.SaveChangesAsync();

        db.QuestionnaireConditions.Add(new QuestionnaireCondition
        {
            TenantId = _fixture.Acme.Id,
            QuestionId = question.Id,
            DependsOnQuestionId = Guid.CreateVersion7(),
            Operator = ConditionOperator.Equals,
            Value = JsonValue.Create(true),
        });

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task A_valid_dependent_question_keeps_its_operator_and_value()
    {
        var questionnaire = Questionnaire("Dependiente");
        var parent = QuestionOf(questionnaire, "auto", 1);
        var child = QuestionOf(questionnaire, "licencia", 2);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            db.Questionnaires.Add(questionnaire);
            db.QuestionnaireQuestions.AddRange(parent, child);
            await db.SaveChangesAsync();

            db.QuestionnaireConditions.Add(new QuestionnaireCondition
            {
                TenantId = _fixture.Acme.Id,
                QuestionId = child.Id,
                DependsOnQuestionId = parent.Id,
                Operator = ConditionOperator.Equals,
                Value = JsonValue.Create(true),
            });

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);
        var condition = await read.QuestionnaireConditions.AsNoTracking().SingleAsync();
        Assert.Equal(ConditionOperator.Equals, condition.Operator);
        Assert.True(condition.Value!.GetValue<bool>());
        Assert.Equal(parent.Id, condition.DependsOnQuestionId);
        await readTransaction.CommitAsync();
    }

    [Fact]
    public async Task A_decision_stores_its_answers_and_its_actor()
    {
        var seed = await SeedApplicationAsync("decision");

        var answers = new JsonArray
        {
            new JsonObject { ["code"] = "auto", ["value"] = true },
            new JsonObject { ["code"] = "licencia", ["value"] = "A" },
        };

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            db.ScreeningDecisions.Add(new ScreeningDecision
            {
                TenantId = _fixture.Acme.Id,
                ApplicationId = seed.ApplicationId,
                Result = ScreeningResult.Passed,
                Answers = answers,
                Summary = "Cumple los requisitos del puesto.",
                DecidedBy = seed.ActorId,
            });

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var decision = await read.ScreeningDecisions.AsNoTracking().SingleAsync();
        Assert.Equal(ScreeningResult.Passed, decision.Result);
        Assert.Equal(seed.ActorId, decision.DecidedBy);
        Assert.Equal("Cumple los requisitos del puesto.", decision.Summary);
        Assert.Equal("auto", decision.Answers[0]!["code"]!.GetValue<string>());
        Assert.True(decision.Answers[0]!["value"]!.GetValue<bool>());

        await readTransaction.CommitAsync();
    }

    private Questionnaire Questionnaire(string name) => new()
    {
        TenantId = _fixture.Acme.Id,
        Scope = QuestionnaireScope.General,
        Name = name,
        Active = false,
    };

    private QuestionnaireQuestion QuestionOf(Questionnaire questionnaire, string code, short order) => new()
    {
        TenantId = _fixture.Acme.Id,
        QuestionnaireId = questionnaire.Id,
        Code = code,
        OrderNo = order,
        Kind = QuestionKind.YesNo,
        Prompt = $"¿{code}?",
    };

    private async Task<Seed> SeedApplicationAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stage = await db.PipelineStages.OrderBy(candidate => candidate.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(candidate => candidate.Key).FirstAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"QT-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"QT-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
        candidate.Register("Persona Evaluada", $"evaluada-{Guid.NewGuid():N}@example.test", phone: null);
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

        return new Seed(application.Id, actor.Id);
    }

    private sealed record Seed(Guid ApplicationId, Guid ActorId);
}
