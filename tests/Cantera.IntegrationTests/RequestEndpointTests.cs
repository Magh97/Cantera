using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-028. The criterion is one line — a replacement without the person who left returns
/// REPLACEMENT_EMPLOYEE_REQUIRED — and the rest proves that the happy path stores what the
/// approval screen will read: the chair, the money as a string, the round, and the exit date the
/// replacement inherited instead of one somebody typed.
/// </summary>
public sealed class RequestEndpointTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly string[] OneResponsibility = ["Atender la operación"];

    private readonly PostgresFixture _fixture;

    public RequestEndpointTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_new_request_is_created_in_draft_with_its_money_and_reason()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "REQNEW");
        var position = await PositionAsync(client, "REQNEW", unit);
        var template = await TemplateAsync(client, "REQNEW", position);

        var created = await client.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "new",
            positionId = position,
            templateId = template,
            headcount = 2,
            targetStartDate = "2026-04-01",
            justification = "Crecimiento de la operación en el corredor norte para el segundo trimestre",
            budgetMonthly = "42000.5000",
            fundingSource = "Presupuesto de operación",
        }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var body = await created.Content.ReadFromJsonAsync<RequestBody>(CancellationToken.None);

        Assert.NotNull(body);
        Assert.Equal("new", body.Kind);
        Assert.Equal("draft", body.Status);
        Assert.Equal(2, body.Headcount);
        Assert.Equal(new DateOnly(2026, 4, 1), body.TargetStartDate);
        Assert.Equal("42000.5000", body.BudgetMonthly);
        Assert.Equal(1, body.ApprovalRound);
        Assert.Equal(position, body.PositionId);
        Assert.Equal(unit, body.UnitId);
        Assert.Equal(template, body.TemplateId);
        Assert.Null(body.ReplacesEmployeeId);
        Assert.NotEqual(Guid.Empty, body.RequesterId);
    }

    [Fact]
    public async Task A_replacement_without_somebody_who_left_returns_its_code()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "REQNONE");
        var position = await PositionAsync(client, "REQNONE", unit);
        var template = await TemplateAsync(client, "REQNONE", position);

        var draft = new
        {
            kind = "replacement",
            templateId = template,
            justification = "La persona titular renunció y la plaza sigue en la estructura aprobada",
            budgetMonthly = "30000.0000",
            fundingSource = "Presupuesto de operación",
        };

        var withoutEmployee = await client.PostAsJsonAsync("/api/v1/requests", draft, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, withoutEmployee.StatusCode);
        var noEmployee = await withoutEmployee.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("REPLACEMENT_EMPLOYEE_REQUIRED", noEmployee!.Code);
        Assert.Equal("replacesEmployeeId", noEmployee.Field);

        var stillOnTheRoster = await CreateEmployeeAsync(client, "REQ-ACTIVE", position, unit);
        var withActive = await client.PostAsJsonAsync(
            "/api/v1/requests",
            new
            {
                draft.kind,
                draft.templateId,
                draft.justification,
                draft.budgetMonthly,
                draft.fundingSource,
                replacesEmployeeId = stillOnTheRoster,
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, withActive.StatusCode);
        var active = await withActive.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("REPLACEMENT_EMPLOYEE_REQUIRED", active!.Code);
    }

    [Fact]
    public async Task A_replacement_inherits_the_position_and_the_exit_date()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "REQLEFT");
        var position = await PositionAsync(client, "REQLEFT", unit);
        var template = await TemplateAsync(client, "REQLEFT", position);
        var departed = await TerminatedEmployeeAsync(position, unit, new DateOnly(2026, 2, 15));

        var created = await client.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "replacement",
            templateId = template,
            replacesEmployeeId = departed,
            justification = "La persona titular salió y la plaza queda vacante en la misma unidad",
            budgetMonthly = "31500.0000",
            fundingSource = "Presupuesto de operación",
        }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var body = await created.Content.ReadFromJsonAsync<RequestBody>(CancellationToken.None);

        Assert.NotNull(body);
        Assert.Equal("replacement", body.Kind);
        Assert.Equal(position, body.PositionId);
        Assert.Equal(unit, body.UnitId);
        Assert.Equal(departed, body.ReplacesEmployeeId);
        // ORG-10: the date comes from the departure, not from the request body.
        Assert.Equal(new DateOnly(2026, 2, 15), body.TargetStartDate);
    }

    [Fact]
    public async Task A_justification_under_forty_characters_is_refused_on_the_field()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "REQSHORT");
        var position = await PositionAsync(client, "REQSHORT", unit);
        var template = await TemplateAsync(client, "REQSHORT", position);

        var created = await client.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "new",
            positionId = position,
            templateId = template,
            justification = new string('a', 39),
            budgetMonthly = "10000.0000",
            fundingSource = "Operación",
        }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("justification", body.Field);
    }

    [Fact]
    public async Task A_template_from_another_position_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "REQMIX");
        var position = await PositionAsync(client, "REQMIX", unit);
        var other = await PositionAsync(client, "REQMIX-OTHER", unit);
        var template = await TemplateAsync(client, "REQMIX", other);

        var created = await client.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "new",
            positionId = position,
            templateId = template,
            justification = "Necesitamos cubrir la plaza con la plantilla que le corresponde",
            budgetMonthly = "18000.0000",
            fundingSource = "Operación",
        }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("templateId", body.Field);
    }

    [Fact]
    public async Task An_account_without_the_role_cannot_raise_a_request()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var recruiter = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(recruiter, "REQROLE");
        var position = await PositionAsync(recruiter, "REQROLE", unit);
        var template = await TemplateAsync(recruiter, "REQROLE", position);

        using var approver = await ClientAsync(factory, RoleKeys.Approver);

        var created = await approver.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "new",
            positionId = position,
            templateId = template,
            justification = "Un aprobador no levanta solicitudes en este flujo, solo las decide.",
            budgetMonthly = "15000.0000",
            fundingSource = "Operación",
        }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, created.StatusCode);
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory) =>
        await ClientAsync(factory, RoleKeys.Recruiter);

    private async Task<HttpClient> ClientAsync(CanteraApiFactory factory, string roleKey)
    {
        var email = $"request-{Guid.NewGuid():N}"[..20] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, roleKey);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await TokenAsync(client, email));

        return client;
    }

    private static async Task<string> TokenAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None))!.AccessToken;
    }

    private static async Task<Guid> UnitAsync(HttpClient client, string code)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/org-units", new { code, name = $"Unidad {code}" }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> PositionAsync(HttpClient client, string code, Guid unitId)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code = $"{code}-P", title = $"Puesto {code}", unitId, singleHeadcount = false },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> TemplateAsync(HttpClient client, string name, Guid positionId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/job-templates", new
        {
            name = $"Plantilla {name}",
            purpose = "Cubrir la plaza",
            description = "Descripción del puesto",
            positionId,
            salaryMin = "15000.0000",
            salaryMax = "24000.0000",
            responsibilities = OneResponsibility,
            skills = Array.Empty<object>(),
        }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> CreateEmployeeAsync(HttpClient client, string number, Guid positionId, Guid unitId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/employees", new
        {
            employeeNumber = number,
            fullName = $"Persona {number}",
            positionId,
            unitId,
            hireDate = "2024-01-10",
        }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    /// <summary>
    /// T-029 owns the termination endpoint, so until it exists the departure is written the way the
    /// database will receive it: one row, with the date and the kind the rule requires.
    /// </summary>
    private async Task<Guid> TerminatedEmployeeAsync(Guid positionId, Guid unitId, DateOnly exitDate)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var employee = new Employee
        {
            TenantId = _fixture.Login.Id,
            EmployeeNumber = $"REQ-{Guid.NewGuid():N}"[..12],
            FullName = "Quien salió",
            PositionId = positionId,
            UnitId = unitId,
            HireDate = new DateOnly(2020, 5, 4),
            Status = EmployeeStatus.Terminated,
            TerminationKind = TerminationKind.Voluntary,
            TerminationDate = exitDate,
        };

        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return employee.Id;
    }

    private sealed record IdBody(Guid Id);

    private sealed record TokenBody(string AccessToken, string RefreshToken, int ExpiresIn);

    private sealed record RequestBody(
        Guid Id,
        string Kind,
        string Status,
        Guid UnitId,
        Guid TemplateId,
        Guid PositionId,
        short Headcount,
        DateOnly? TargetStartDate,
        string Justification,
        string BudgetMonthly,
        string FundingSource,
        Guid? ReplacesEmployeeId,
        Guid? OnBehalfOfEmployeeId,
        short ApprovalRound,
        Guid RequesterId);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
