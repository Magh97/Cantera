using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Domain.Questionnaires;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-063, SCR-01, SCR-02 and SCR-08. A questionnaire is created whole, read back with its conditions,
/// and edited without losing the version an application already answered. Invalid trees are refused
/// before the database sees them.
/// </summary>
public sealed class QuestionnaireEndpointTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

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

    public QuestionnaireEndpointTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Editing_a_questionnaire_in_use_creates_the_next_version_and_keeps_the_first()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterAsync(factory);
        var vacancyId = await VacancyAsync("quest");

        var created = await CreateAsync(client, "Cuestionario general", TwoQuestions());
        Assert.Equal(1, created.Version);
        Assert.True(created.Active);
        Assert.Equal(2, created.Questions.Count);
        Assert.Equal("auto", created.Questions[1].Condition!.DependsOnCode);

        await AttachAsync(created.Id, vacancyId, created.Version);

        var revised = await client.PatchAsJsonAsync(
            $"/api/v1/questionnaires/{created.Id}",
            Body("Cuestionario general (revisado)", [
                Question("auto", 1, "yes_no", "¿Tienes auto propio?"),
            ]),
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, revised.StatusCode);
        var version2 = await revised.Content.ReadFromJsonAsync<QuestionnaireBody>(Json, CancellationToken.None);

        Assert.NotNull(version2);
        Assert.Equal(2, version2.Version);
        Assert.NotEqual(created.Id, version2.Id);
        Assert.Single(version2.Questions);

        var original = await client.GetFromJsonAsync<QuestionnaireBody>(
            $"/api/v1/questionnaires/{created.Id}", Json, CancellationToken.None);

        Assert.NotNull(original);
        Assert.Equal(1, original.Version);
        Assert.Equal(2, original.Questions.Count);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        var link = await db.VacancyQuestionnaires.AsNoTracking().SingleAsync(link => link.VacancyId == vacancyId);
        Assert.Equal(created.Id, link.QuestionnaireId);
        Assert.Equal(1, link.QuestionnaireVersion);
        await transaction.CommitAsync();
    }

    [Fact]
    public async Task A_condition_that_points_nowhere_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterAsync(factory);

        var response = await client.PostAsJsonAsync(
            "/api/v1/questionnaires",
            Body("Condición rota", [
                Question("licencia", 1, "text", "Licencia", dependsOn: "no-existe"),
            ]),
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("QUESTION_CONDITION_INVALID", error!.Code);
    }

    [Fact]
    public async Task A_cycle_of_conditions_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterAsync(factory);

        var response = await client.PostAsJsonAsync(
            "/api/v1/questionnaires",
            Body("Ciclo", [
                Question("a", 1, "yes_no", "Pregunta A", dependsOn: "b"),
                Question("b", 2, "yes_no", "Pregunta B", dependsOn: "a"),
            ]),
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("QUESTION_CONDITION_INVALID", error!.Code);
    }

    private static object Body(string name, object[] questions) => new
    {
        name,
        scope = "general",
        questions,
    };

    private static object[] TwoQuestions() =>
    [
        Question("auto", 1, "yes_no", "¿Tienes auto propio?"),
        Question("licencia", 2, "text", "¿Qué licencia tienes?", required: false, dependsOn: "auto"),
    ];

    private static object Question(
        string code,
        short orderNo,
        string kind,
        string prompt,
        bool required = true,
        string? dependsOn = null) => new
    {
        code,
        orderNo,
        kind,
        prompt,
        required,
        knockout = false,
        redFlag = false,
        condition = dependsOn is null
            ? null
            : new { dependsOnCode = dependsOn, @operator = "equals", value = true },
    };

    private static async Task<QuestionnaireBody> CreateAsync(HttpClient client, string name, object[] questions)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/questionnaires", Body(name, questions), CancellationToken.None);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<QuestionnaireBody>(Json, CancellationToken.None))!;
    }

    private async Task AttachAsync(Guid questionnaireId, Guid vacancyId, int version)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        db.VacancyQuestionnaires.Add(new VacancyQuestionnaire
        {
            TenantId = _fixture.Login.Id,
            VacancyId = vacancyId,
            QuestionnaireId = questionnaireId,
            QuestionnaireVersion = version,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private async Task<Guid> VacancyAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Login.Id,
            Code = $"QE-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"QE-{prefix}-P-{Guid.NewGuid():N}"[..20],
            Title = $"Puesto {prefix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = _fixture.Login.Id,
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
            TenantId = _fixture.Login.Id,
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
            TenantId = _fixture.Login.Id,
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

        return vacancy.Id;
    }

    private async Task<HttpClient> RecruiterAsync(CanteraApiFactory factory)
    {
        var email = $"quest-{Guid.NewGuid():N}"[..16] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None))!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private sealed record QuestionnaireBody(
        Guid Id,
        string Scope,
        string Name,
        int Version,
        bool Active,
        List<QuestionBody> Questions);

    private sealed record QuestionBody(
        Guid Id,
        string Code,
        short OrderNo,
        string Kind,
        string Prompt,
        bool Required,
        ConditionBody? Condition);

    private sealed record ConditionBody(Guid DependsOnQuestionId, string DependsOnCode, string Operator, string? Value);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
