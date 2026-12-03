using Cantera.Domain.Iam;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-029. The criterion is two facts: after the termination the position counts no holder, and the
/// action is in the audit log. The rest proves the three refusals ORG-08 names â€” a future date, a
/// missing reason and a second departure â€” answer with TERMINATION_INVALID on the field that is
/// wrong, so the screen can put the message where the person is looking.
/// </summary>
public sealed class TerminationTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly DateOnly LeftOn = new(2026, 5, 31);

    private readonly PostgresFixture _fixture;

    public TerminationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_termination_frees_the_position_and_is_audited()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "TRMFREE");
        var position = await PositionAsync(client, "TRMFREE", unit, singleHeadcount: true);
        var employee = await EmployeeAsync(client, "TRM-1", position, unit);

        var terminated = await client.PostAsJsonAsync(
            $"/api/v1/employees/{employee}/terminate",
            new { kind = "voluntary", date = "2026-05-31", reason = "Renuncia voluntaria para mudarse de ciudad" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, terminated.StatusCode);

        var body = await terminated.Content.ReadFromJsonAsync<EmployeeBody>(CancellationToken.None);
        Assert.NotNull(body);
        Assert.Equal("terminated", body.Status);
        Assert.Equal(new DateOnly(2026, 5, 31), body.TerminationDate);
        Assert.Equal("voluntary", body.TerminationKind);
        Assert.Equal("Renuncia voluntaria para mudarse de ciudad", body.TerminationReason);

        // The position counts no holder: the same single-headcount chair accepts the next person.
        var successor = await client.PostAsJsonAsync("/api/v1/employees", new
        {
            employeeNumber = "TRM-2",
            fullName = "Quien entra",
            positionId = position,
            unitId = unit,
            hireDate = "2026-06-01",
        }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, successor.StatusCode);

        var entry = await AuditEntryAsync(employee);
        Assert.NotNull(entry);
        Assert.Equal("terminate", entry.Action);
        Assert.Contains("active", entry.Before!, StringComparison.Ordinal);
        Assert.Contains("2026-05-31", entry.After!, StringComparison.Ordinal);
        Assert.Equal("Renuncia voluntaria para mudarse de ciudad", entry.Reason);
        Assert.NotNull(entry.ActorId);
    }

    [Fact]
    public async Task A_date_in_the_future_is_refused_on_the_field()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "TRMFUT");
        var position = await PositionAsync(client, "TRMFUT", unit, singleHeadcount: false);
        var employee = await EmployeeAsync(client, "TRM-FUT", position, unit);

        var tomorrow = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var refused = await client.PostAsJsonAsync(
            $"/api/v1/employees/{employee}/terminate",
            new { kind = "involuntary", date = tomorrow, reason = "AÃºn no ha pasado" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var failure = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("TERMINATION_INVALID", failure!.Code);
        Assert.Equal("date", failure.Field);
    }

    [Fact]
    public async Task A_termination_without_a_reason_is_refused_on_the_field()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "TRMNOR");
        var position = await PositionAsync(client, "TRMNOR", unit, singleHeadcount: false);
        var employee = await EmployeeAsync(client, "TRM-NOR", position, unit);

        var refused = await client.PostAsJsonAsync(
            $"/api/v1/employees/{employee}/terminate",
            new { kind = "voluntary", date = LeftOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), reason = "   " },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var failure = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("TERMINATION_INVALID", failure!.Code);
        Assert.Equal("reason", failure.Field);
    }

    [Fact]
    public async Task A_second_termination_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(client, "TRMTWO");
        var position = await PositionAsync(client, "TRMTWO", unit, singleHeadcount: false);
        var employee = await EmployeeAsync(client, "TRM-TWO", position, unit);

        var first = await client.PostAsJsonAsync(
            $"/api/v1/employees/{employee}/terminate",
            new { kind = "voluntary", date = LeftOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), reason = "Renuncia" },
            CancellationToken.None);
        first.EnsureSuccessStatusCode();

        var second = await client.PostAsJsonAsync(
            $"/api/v1/employees/{employee}/terminate",
            new { kind = "involuntary", date = LeftOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), reason = "Otra vez" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, second.StatusCode);
        var failure = await second.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("TERMINATION_INVALID", failure!.Code);
        Assert.Equal("status", failure.Field);
    }

    [Fact]
    public async Task An_approver_cannot_record_a_termination()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var recruiter = await RecruiterClientAsync(factory);
        var unit = await UnitAsync(recruiter, "TRMROLE");
        var position = await PositionAsync(recruiter, "TRMROLE", unit, singleHeadcount: false);
        var employee = await EmployeeAsync(recruiter, "TRM-ROLE", position, unit);

        using var approver = await ClientAsync(factory, RoleKeys.Approver);

        var refused = await approver.PostAsJsonAsync(
            $"/api/v1/employees/{employee}/terminate",
            new { kind = "voluntary", date = LeftOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), reason = "Renuncia" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    private async Task<Domain.Audit.AuditEntry?> AuditEntryAsync(Guid employeeId)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        return await db.AuditLog
            .AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.Entity == "employee" && entry.EntityId == employeeId && entry.Action == "terminate");
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory) =>
        await ClientAsync(factory, RoleKeys.Recruiter);

    private async Task<HttpClient> ClientAsync(CanteraApiFactory factory, string roleKey)
    {
        var email = $"trm-{Guid.NewGuid():N}"[..18] + "@login.test";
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

    private static async Task<Guid> PositionAsync(HttpClient client, string code, Guid unitId, bool singleHeadcount)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code = $"{code}-P", title = $"Puesto {code}", unitId, singleHeadcount },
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
            hireDate = "2024-02-01",
        }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private sealed record IdBody(Guid Id);

    private sealed record TokenBody(string AccessToken, string RefreshToken, int ExpiresIn);

    private sealed record EmployeeBody(
        Guid Id,
        string EmployeeNumber,
        string Status,
        DateOnly? TerminationDate,
        string? TerminationKind,
        string? TerminationReason);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}

