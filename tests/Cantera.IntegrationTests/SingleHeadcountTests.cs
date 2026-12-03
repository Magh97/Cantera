using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-033 and ORG-11. The criterion is one row: a second active employee in a single-headcount chair
/// is `POSITION_OCCUPIED`. The rest proves the rule holds on every door it can walk through — the
/// database itself, the edit that moves somebody in, and an import whose file fills the same chair
/// twice — because a rule that only the create screen applies is a rule a spreadsheet ignores.
/// </summary>
public sealed class SingleHeadcountTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public SingleHeadcountTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_database_refuses_a_second_holder_even_when_the_use_case_is_bypassed()
    {
        var (unit, position) = await SeedSingleChairAsync("db");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.Employees.Add(Holder(_fixture.Acme.Id, "DB-1", position.Id, unit.Id));
        await db.SaveChangesAsync();

        db.Employees.Add(Holder(_fixture.Acme.Id, "DB-2", position.Id, unit.Id));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var refusal = Assert.IsType<Npgsql.PostgresException>(failure.InnerException);

        Assert.Equal("employee_single_headcount", refusal.ConstraintName);
    }

    [Fact]
    public async Task Moving_an_employee_into_an_occupied_chair_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var code = $"MV{Guid.NewGuid():N}"[..8];
        var unit = await UnitAsync(client, code);
        var occupied = await PositionAsync(client, $"{code}-TAKEN", unit, singleHeadcount: true);
        var free = await PositionAsync(client, $"{code}-FREE", unit, singleHeadcount: true);
        var other = await PositionAsync(client, $"{code}-OPEN", unit, singleHeadcount: false);

        await EmployeeAsync(client, $"{code}-A", occupied, unit);
        var mover = await EmployeeAsync(client, $"{code}-B", other, unit);
        _ = free;

        var refused = await client.PatchAsJsonAsync(
            $"/api/v1/employees/{mover}",
            new { positionId = occupied },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(
            "POSITION_OCCUPIED",
            (await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Code);
    }

    [Fact]
    public async Task An_import_that_fills_one_chair_twice_reports_it_in_the_preview_and_in_the_run()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var code = $"SH{Guid.NewGuid():N}"[..8];
        var unit = await UnitAsync(client, code);
        await PositionAsync(client, $"{code}-P", unit, singleHeadcount: true);

        var file = $"""
            numero_empleado;nombre_completo;correo_trabajo;puesto;fecha_ingreso
            {code}-1;Persona Uno;{code}-1@acme.test;{code}-P;2024-01-15
            {code}-2;Persona Dos;{code}-2@acme.test;{code}-P;2024-01-15
            """;

        var preview = await ImportAsync(client, file, preview: true);
        var previewed = await preview.Content.ReadFromJsonAsync<ImportBody>(CancellationToken.None);

        // The preview predicts the run: the file fills the chair, so the second row is already refused.
        Assert.Equal(1, previewed!.Created);
        Assert.Equal(1, previewed.Rejected);
        Assert.Contains(previewed.Rows, row => row.Code == "POSITION_OCCUPIED");

        var run = await ImportAsync(client, file, preview: false);
        var imported = await run.Content.ReadFromJsonAsync<ImportBody>(CancellationToken.None);

        Assert.Equal(previewed.Created, imported!.Created);
        Assert.Equal(previewed.Rejected, imported.Rejected);

        var roster = await client.GetFromJsonAsync<List<EmployeeBody>>("/api/v1/employees", CancellationToken.None);
        Assert.Single(roster!, employee => employee.EmployeeNumber.StartsWith(code, StringComparison.Ordinal));
    }

    private async Task<(OrgUnit Unit, Position Position)> SeedSingleChairAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var unit = new OrgUnit { TenantId = _fixture.Acme.Id, Code = $"SHC-{prefix}-{Guid.NewGuid():N}"[..16], Name = "Unidad" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"SHC-{prefix}-P-{Guid.NewGuid():N}"[..20],
            Title = "Silla única",
            SingleHeadcount = true,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (unit, position);
    }

    private static Employee Holder(Guid tenantId, string number, Guid positionId, Guid unitId) => new()
    {
        TenantId = tenantId,
        EmployeeNumber = $"{number}-{Guid.NewGuid():N}"[..16],
        FullName = $"Persona {number}",
        PositionId = positionId,
        UnitId = unitId,
        HireDate = new DateOnly(2024, 1, 1),
    };

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory)
    {
        var email = $"shc-{Guid.NewGuid():N}"[..16] + "@login.test";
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

    private static async Task<Guid> UnitAsync(HttpClient client, string code)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/org-units", new { code, name = $"Unidad {code}" }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> PositionAsync(HttpClient client, string code, Guid unitId, bool singleHeadcount)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code, title = $"Puesto {code}", unitId, singleHeadcount },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> EmployeeAsync(HttpClient client, string number, Guid positionId, Guid unitId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/employees", new
        {
            employeeNumber = number,
            fullName = $"Persona {number}",
            positionId,
            unitId,
            hireDate = "2024-01-10",
        }, CancellationToken.None);

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"employee {number}: {response.StatusCode} {body}");

        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<HttpResponseMessage> ImportAsync(HttpClient client, string content, bool preview)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(content, Encoding.UTF8), "file", "roster.csv");

        return await client.PostAsync($"/api/v1/employees/import?preview={preview.ToString().ToLowerInvariant()}", form, CancellationToken.None);
    }

    private sealed record IdBody(Guid Id);

    private sealed record TokenBody(string AccessToken, string RefreshToken, int ExpiresIn);

    private sealed record RowBody(int Line, string EmployeeNumber, string Status, string? Code);

    private sealed record ImportBody(bool Preview, int Created, int Updated, int Rejected, List<RowBody> Rows);

    private sealed record EmployeeBody(Guid Id, string EmployeeNumber);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
