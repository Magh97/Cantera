using Cantera.Domain.Iam;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-013. The criterion is one line — two employees with the same number return
/// EMPLOYEE_NUMBER_TAKEN — and the rest of the file exists because a roster that only proves
/// its unique index is a roster that cannot be filled.
/// </summary>
public sealed class EmployeeEndpointTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public EmployeeEndpointTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Two_employees_with_the_same_number_are_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var position = await PositionAsync(client, "EMPDUP", singleHeadcount: false);

        await CreateEmployeeAsync(client, "DUP-1", position);

        var repeated = await client.PostAsJsonAsync(
            "/api/v1/employees",
            new { employeeNumber = "DUP-1", fullName = "Otra persona", positionId = position, hireDate = "2024-01-10" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        var body = await repeated.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("EMPLOYEE_NUMBER_TAKEN", body!.Code);
        Assert.Equal("employeeNumber", body.Field);
    }

    [Fact]
    public async Task Two_employees_with_the_same_work_email_are_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var position = await PositionAsync(client, "EMPMAIL", singleHeadcount: false);

        await CreateEmployeeAsync(client, "EMP-M1", position);

        var repeated = await client.PostAsJsonAsync(
            "/api/v1/employees",
            new
            {
                employeeNumber = "EMP-M2",
                fullName = "Otra persona",
                workEmail = "emp-m1@acme.test",
                positionId = position,
                hireDate = "2024-01-10",
            },
            CancellationToken.None);

        // The account is recognized as a person by this email, so a second holder is a second person
        // the product cannot tell apart.
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        var body = await repeated.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("EMAIL_ALREADY_EXISTS", body!.Code);
        Assert.Equal("workEmail", body.Field);
    }

    [Fact]
    public async Task A_new_employee_reads_back_with_position_unit_and_manager()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var position = await PositionAsync(client, "EMPREAD", singleHeadcount: false);

        var manager = await CreateEmployeeAsync(client, "EMP-M", position);
        var created = await CreateEmployeeAsync(client, "EMP-E", position, manager);

        var loaded = await client.GetFromJsonAsync<EmployeeBody>($"/api/v1/employees/{created}", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal("EMP-E", loaded.EmployeeNumber);
        Assert.Equal(position, loaded.PositionId);
        Assert.NotEqual(Guid.Empty, loaded.UnitId);
        Assert.Equal(manager, loaded.ManagerId);
        Assert.Equal("active", loaded.Status);
    }

    [Fact]
    public async Task A_single_headcount_position_refuses_the_second_holder()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var position = await PositionAsync(client, "EMPSINGLE", singleHeadcount: true);

        await CreateEmployeeAsync(client, "EMP-S1", position);

        var second = await client.PostAsJsonAsync(
            "/api/v1/employees",
            new { employeeNumber = "EMP-S2", fullName = "Segunda persona", positionId = position, hireDate = "2024-03-01" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var body = await second.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("POSITION_OCCUPIED", body!.Code);
    }

    [Fact]
    public async Task The_manager_override_is_set_and_cleared_explicitly()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var position = await PositionAsync(client, "EMPMGR", singleHeadcount: false);

        var manager = await CreateEmployeeAsync(client, "EMP-BOSS", position);
        var employee = await CreateEmployeeAsync(client, "EMP-REP", position);

        var assigned = await client.PatchAsJsonAsync(
            $"/api/v1/employees/{employee}",
            new { managerId = manager },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        Assert.Equal(manager, (await assigned.Content.ReadFromJsonAsync<EmployeeBody>(CancellationToken.None))!.ManagerId);

        // Explicit null means "derive it from the line", which is a decision, not an omission.
        var cleared = await client.PatchAsJsonAsync(
            $"/api/v1/employees/{employee}",
            new { managerId = (Guid?)null },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Null((await cleared.Content.ReadFromJsonAsync<EmployeeBody>(CancellationToken.None))!.ManagerId);
    }

    [Fact]
    public async Task Moving_the_position_carries_the_unit_with_it()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var firstUnit = await UnitAsync(client, "EMPU1");
        var secondUnit = await UnitAsync(client, "EMPU2");
        var firstPosition = await PositionInUnitAsync(client, "EMPP1", firstUnit, singleHeadcount: false);
        var secondPosition = await PositionInUnitAsync(client, "EMPP2", secondUnit, singleHeadcount: false);

        var employee = await CreateEmployeeAsync(client, "EMP-MOVE", firstPosition);

        var moved = await client.PatchAsJsonAsync(
            $"/api/v1/employees/{employee}",
            new { positionId = secondPosition },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        var body = await moved.Content.ReadFromJsonAsync<EmployeeBody>(CancellationToken.None);
        Assert.Equal(secondPosition, body!.PositionId);
        Assert.Equal(secondUnit, body.UnitId);
    }

    [Fact]
    public async Task Asking_for_a_unit_the_position_does_not_belong_to_is_a_validation_refusal()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var position = await PositionAsync(client, "EMPUCHK", singleHeadcount: false);
        var otherUnit = await UnitAsync(client, "EMPUOTHER");

        var refused = await client.PostAsJsonAsync(
            "/api/v1/employees",
            new
            {
                employeeNumber = "EMP-UCHK",
                fullName = "Unidad ajena",
                positionId = position,
                unitId = otherUnit,
                hireDate = "2024-05-01",
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("unitId", body.Field);
    }

    [Fact]
    public async Task An_approver_reads_the_roster_and_cannot_add_to_it()
    {
        await _fixture.CreateUserAsync("roster-approver@login.test", Password, RoleKeys.Approver);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await TokenAsync(client, "roster-approver@login.test"));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/employees", CancellationToken.None)).StatusCode);

        var refused = await client.PostAsJsonAsync(
            "/api/v1/employees",
            new { employeeNumber = "NOPE-1", fullName = "Sin permiso", positionId = Guid.CreateVersion7(), hireDate = "2024-01-01" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory)
    {
        var email = $"roster-{Guid.NewGuid():N}"[..16] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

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

    [Fact]
    public async Task Moving_an_employee_records_the_previous_position_in_the_history()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var first = await PositionAsync(client, "EMPHIS-A", singleHeadcount: false);
        var second = await PositionAsync(client, "EMPHIS-B", singleHeadcount: false);
        var created = await CreateEmployeeAsync(client, "EMP-H1", first);

        var moved = await client.PatchAsJsonAsync(
            $"/api/v1/employees/{created}",
            new { positionId = second },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);

        var loaded = await client.GetFromJsonAsync<EmployeeBody>(
            $"/api/v1/employees/{created}", CancellationToken.None);

        Assert.NotNull(loaded);
        var entry = Assert.Single(loaded.History);
        Assert.Equal(first, entry.FromPositionId);
        Assert.Equal(second, entry.ToPositionId);
        Assert.False(string.IsNullOrWhiteSpace(entry.ActorName));
        Assert.NotNull(entry.FromPosition);
        Assert.NotNull(entry.ToPosition);
    }

    private static async Task<Guid> UnitAsync(HttpClient client, string code)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/org-units", new { code, name = $"Unidad {code}" }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<UnitBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> PositionInUnitAsync(HttpClient client, string code, Guid unitId, bool singleHeadcount)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code, title = $"Puesto {code}", unitId, singleHeadcount },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PositionBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> PositionAsync(HttpClient client, string prefix, bool singleHeadcount)
    {
        var unit = await UnitAsync(client, $"{prefix}-U");
        return await PositionInUnitAsync(client, $"{prefix}-P", unit, singleHeadcount);
    }

    private static async Task<Guid> CreateEmployeeAsync(HttpClient client, string number, Guid positionId, Guid? managerId = null)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/employees",
            new
            {
                employeeNumber = number,
                fullName = $"Persona {number}",
                workEmail = $"{number.ToLowerInvariant()}@acme.test",
                positionId,
                managerId,
                hireDate = "2023-06-01",
            },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<EmployeeBody>(CancellationToken.None))!.Id;
    }

    private sealed record UnitBody(Guid Id, string Code);

    private sealed record PositionBody(Guid Id, string Code);

    private sealed record EmployeeBody(
        Guid Id,
        string EmployeeNumber,
        string FullName,
        string? WorkEmail,
        Guid PositionId,
        Guid UnitId,
        Guid? ManagerId,
        DateOnly HireDate,
        string Status,
        List<HistoryBody> History);

    private sealed record HistoryBody(
        Guid Id,
        DateTimeOffset OccurredAt,
        Guid? ActorId,
        string? ActorRole,
        string? ActorName,
        Guid? FromPositionId,
        string? FromPosition,
        Guid? FromUnitId,
        string? FromUnit,
        Guid? ToPositionId,
        string? ToPosition,
        Guid? ToUnitId,
        string? ToUnit);

    private sealed record TokenBody(string AccessToken, string RefreshToken, int ExpiresIn);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
