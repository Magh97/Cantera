using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-042. The create endpoint applies the rules of the three new kinds: the temporary window, the
/// extension of an approved temporary with a later end, and the termination of an active employee
/// with its day and kind. The domain tests cover the vacancy guard.
/// </summary>
public sealed class RequestKindTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";
    private const string Justification =
        "La plaza sostiene una parte concreta del servicio y no puede quedar vacía.";

    private static readonly string[] Responsibilities = ["Atender la operación"];

    private readonly PostgresFixture _fixture;

    public RequestKindTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_three_new_kinds_are_created_with_their_own_fields()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var setup = await SetupAsync(admin);

        var temporary = await Created<RequestBody>(admin, "/api/v1/requests", new
        {
            kind = "temporary",
            positionId = setup.PositionId,
            templateId = setup.TemplateId,
            headcount = 1,
            targetStartDate = "2027-01-04",
            temporaryEndDate = "2027-04-04",
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        });
        Assert.Equal("temporary", temporary.Kind);
        Assert.Equal(new DateOnly(2027, 1, 4), temporary.TargetStartDate);
        Assert.Equal(new DateOnly(2027, 4, 4), temporary.TemporaryEndDate);

        var termination = await Created<RequestBody>(admin, "/api/v1/requests", new
        {
            kind = "termination",
            templateId = setup.TemplateId,
            headcount = 1,
            terminatesEmployeeId = setup.EmployeeId,
            terminationDate = "2027-02-15",
            terminationKind = "voluntary",
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        });
        Assert.Equal("termination", termination.Kind);
        Assert.Equal(setup.EmployeeId, termination.TerminatesEmployeeId);
        Assert.Equal(new DateOnly(2027, 2, 15), termination.TerminationDate);
        Assert.Equal("voluntary", termination.TerminationKind);

        await ApproveAsync(temporary.Id);

        var extension = await Created<RequestBody>(admin, "/api/v1/requests", new
        {
            kind = "extension",
            extendsRequestId = temporary.Id,
            templateId = setup.TemplateId,
            headcount = 1,
            temporaryEndDate = "2027-07-04",
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        });
        Assert.Equal("extension", extension.Kind);
        Assert.Equal(temporary.Id, extension.ExtendsRequestId);
        Assert.Equal(new DateOnly(2027, 4, 5), extension.TargetStartDate);
        Assert.Equal(new DateOnly(2027, 7, 4), extension.TemporaryEndDate);
    }

    [Fact]
    public async Task The_invalid_window_the_draft_extension_and_the_unknown_employee_are_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var setup = await SetupAsync(admin);

        var shortWindow = await admin.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "temporary",
            positionId = setup.PositionId,
            templateId = setup.TemplateId,
            headcount = 1,
            targetStartDate = "2027-04-04",
            temporaryEndDate = "2027-01-04",
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, shortWindow.StatusCode);
        Assert.Equal("temporaryEndDate", (await Error(shortWindow)).Field);

        var draft = await Created<RequestBody>(admin, "/api/v1/requests", new
        {
            kind = "temporary",
            positionId = setup.PositionId,
            templateId = setup.TemplateId,
            headcount = 1,
            targetStartDate = "2027-01-04",
            temporaryEndDate = "2027-04-04",
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        });

        var draftExtension = await admin.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "extension",
            extendsRequestId = draft.Id,
            templateId = setup.TemplateId,
            headcount = 1,
            temporaryEndDate = "2027-07-04",
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, draftExtension.StatusCode);
        Assert.Equal("extendsRequestId", (await Error(draftExtension)).Field);

        var unknownEmployee = await admin.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "termination",
            templateId = setup.TemplateId,
            headcount = 1,
            terminatesEmployeeId = Guid.NewGuid(),
            terminationDate = "2027-02-15",
            terminationKind = "voluntary",
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknownEmployee.StatusCode);
        Assert.Equal("terminatesEmployeeId", (await Error(unknownEmployee)).Field);
    }

    private async Task ApproveAsync(Guid requestId)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var request = await db.HeadcountRequests.SingleAsync(row => row.Id == requestId);
        request.Status = RequestStatus.Approved;

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static async Task<Setup> SetupAsync(HttpClient admin)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

        var unit = await Created<IdBody>(admin, "/api/v1/org-units", new
        {
            code = $"RK-{suffix}",
            name = $"Unidad {suffix}",
        });
        var position = await Created<IdBody>(admin, "/api/v1/positions", new
        {
            code = $"RK-{suffix}-P",
            title = $"Puesto {suffix}",
            unitId = unit.Id,
            singleHeadcount = false,
        });
        var template = await Created<IdBody>(admin, "/api/v1/job-templates", new
        {
            name = $"Plantilla {suffix}",
            purpose = "Sostener el servicio",
            description = "Responsable de una parte concreta del servicio.",
            positionId = position.Id,
            salaryMin = "30000.0000",
            salaryMax = "40000.0000",
            responsibilities = Responsibilities,
            skills = Array.Empty<object>(),
        });
        var employee = await Created<IdBody>(admin, "/api/v1/employees", new
        {
            employeeNumber = $"RK-{suffix}",
            fullName = $"Empleado {suffix}",
            workEmail = $"rk-{suffix.ToLowerInvariant()}@acme.test",
            positionId = position.Id,
            unitId = unit.Id,
            hireDate = "2024-01-15",
        });

        return new Setup(unit.Id, position.Id, template.Id, employee.Id);
    }

    private static async Task<T> Created<T>(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body, CancellationToken.None);
        var content = await response.Content.ReadAsStringAsync(CancellationToken.None);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {response.StatusCode} {content}");

        return (await response.Content.ReadFromJsonAsync<T>(CancellationToken.None))!;
    }

    private static async Task<ErrorBody> Error(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!;

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record Setup(Guid UnitId, Guid PositionId, Guid TemplateId, Guid EmployeeId);

    private sealed record IdBody(Guid Id);

    private sealed record RequestBody(
        Guid Id,
        string Kind,
        string Status,
        DateOnly? TargetStartDate,
        DateOnly? TemporaryEndDate,
        Guid? ExtendsRequestId,
        Guid? TerminatesEmployeeId,
        DateOnly? TerminationDate,
        string? TerminationKind);

    private sealed record ErrorBody(string Code, string? Field);

    private sealed record TokenBody(string AccessToken);
}
