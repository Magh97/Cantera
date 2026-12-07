using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Domain.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-052. The final approval of a termination ends the employee with the date and kind of the
/// request when the date has arrived, does not create a vacancy and does not repeat the effect; a
/// future date stays approved and leaves the employee active.
/// </summary>
public sealed class TerminationApprovalTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";
    private const string Justification =
        "La plaza sostiene una parte concreta del servicio y no puede quedar vacía.";

    private static readonly string[] Responsibilities = ["Sostener el servicio"];

    private readonly PostgresFixture _fixture;

    public TerminationApprovalTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_last_approval_terminates_the_employee_and_there_is_no_vacancy()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var directionEmail = $"term-direction-{suffix}@login.test";
        await _fixture.CreateUserAsync(directionEmail, Password, RoleKeys.Direction);

        var setup = await SetupAsync(admin, suffix);
        var today = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime);

        var request = await Created<RequestBody>(admin, "/api/v1/requests", new
        {
            kind = "termination",
            templateId = setup.TemplateId,
            headcount = 1,
            terminatesEmployeeId = setup.EmployeeId,
            terminationDate = today.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            terminationKind = "voluntary",
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        });

        await Sent(admin, "POST", $"/api/v1/requests/{request.Id}/submit", new { });

        using var direction = await SignedInAsync(factory, directionEmail);
        var approved = await direction.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 2 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

            var employee = await db.Employees.AsNoTracking().SingleAsync(row => row.Id == setup.EmployeeId);
            Assert.Equal(EmployeeStatus.Terminated, employee.Status);
            Assert.Equal(today.AddDays(-1), employee.TerminationDate);
            Assert.Equal(TerminationKind.Voluntary, employee.TerminationKind);

            Assert.True(await db.ProcessEvents.AsNoTracking()
                .AnyAsync(row => row.Entity == "request"
                    && row.EntityId == request.Id
                    && row.Action == "termination.applied"));

            await transaction.CommitAsync();
        }

        var vacancy = await admin.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/vacancy", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, vacancy.StatusCode);

        var again = await direction.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 2 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var future = await SetupEmployeeAsync(admin, suffix, setup.PositionId, setup.UnitId);
        var futureRequest = await Created<RequestBody>(admin, "/api/v1/requests", new
        {
            kind = "termination",
            templateId = setup.TemplateId,
            headcount = 1,
            terminatesEmployeeId = future,
            terminationDate = today.AddDays(3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            terminationKind = "involuntary",
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        });

        await Sent(admin, "POST", $"/api/v1/requests/{futureRequest.Id}/submit", new { });
        await Sent(direction, "POST", $"/api/v1/requests/{futureRequest.Id}/decision",
            new { decision = "approved", level = 2 });

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var employee = await db.Employees.AsNoTracking().SingleAsync(row => row.Id == future);
            Assert.Equal(EmployeeStatus.Active, employee.Status);
            Assert.NotNull(employee.ScheduledTerminationDate);
            Assert.Equal(futureRequest.TerminationDate, employee.ScheduledTerminationDate);

            Assert.True(await db.ProcessEvents.AsNoTracking()
                .AnyAsync(row => row.Entity == "request"
                    && row.EntityId == futureRequest.Id
                    && row.Action == "termination.scheduled"));

            await transaction.CommitAsync();
        }

        var moved = today.AddDays(8);
        await Sent(direction, "POST", $"/api/v1/requests/{futureRequest.Id}/termination/reschedule", new
        {
            date = moved.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            reason = "La persona pidió mover su último día.",
        });

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var employee = await db.Employees.AsNoTracking().SingleAsync(row => row.Id == future);
            Assert.Equal(moved, employee.ScheduledTerminationDate);
            await transaction.CommitAsync();
        }

        await Sent(direction, "POST", $"/api/v1/requests/{futureRequest.Id}/termination/cancel", new
        {
            reason = "La persona decidió quedarse en la empresa.",
        });

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var employee = await db.Employees.AsNoTracking().SingleAsync(row => row.Id == future);
            Assert.Equal(EmployeeStatus.Active, employee.Status);
            Assert.Null(employee.ScheduledTerminationDate);

            var cancelledRequest = await db.HeadcountRequests.AsNoTracking()
                .SingleAsync(row => row.Id == futureRequest.Id);
            Assert.Equal(RequestStatus.Cancelled, cancelledRequest.Status);

            var notices = await db.NotificationLog.AsNoTracking()
                .Where(row => row.SubjectRef == futureRequest.Id)
                .Select(row => row.TemplateKey)
                .ToListAsync();
            Assert.Contains("termination.rescheduled", notices);
            Assert.Contains("termination.cancelled", notices);

            await transaction.CommitAsync();
        }
    }

    private static async Task<Setup> SetupAsync(HttpClient admin, string suffix)
    {
        var unit = await Created<IdBody>(admin, "/api/v1/org-units", new
        {
            code = $"TR-{suffix}",
            name = $"Unidad {suffix}",
        });
        var position = await Created<IdBody>(admin, "/api/v1/positions", new
        {
            code = $"TR-{suffix}-P",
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
        var employee = await SetupEmployeeAsync(admin, suffix, position.Id, unit.Id);

        return new Setup(unit.Id, position.Id, template.Id, employee);
    }

    private static async Task<Guid> SetupEmployeeAsync(
        HttpClient admin, string suffix, Guid positionId, Guid unitId)
    {
        var employee = await Created<IdBody>(admin, "/api/v1/employees", new
        {
            employeeNumber = $"TR-{suffix}-{Guid.NewGuid().ToString("N")[..4]}",
            fullName = $"Empleado baja {suffix}",
            workEmail = $"term-{suffix}-{Guid.NewGuid().ToString("N")[..4]}@acme.test",
            positionId,
            unitId,
            hireDate = "2024-01-15",
        });

        return employee.Id;
    }

    private static async Task Sent(HttpClient client, string method, string path, object body)
    {
        var response = await client.SendAsync(
            new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(body) },
            CancellationToken.None);
        var content = await response.Content.ReadAsStringAsync(CancellationToken.None);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {response.StatusCode} {content}");
    }

    private static async Task<T> Created<T>(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body, CancellationToken.None);
        var content = await response.Content.ReadAsStringAsync(CancellationToken.None);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {response.StatusCode} {content}");

        return (await response.Content.ReadFromJsonAsync<T>(CancellationToken.None))!;
    }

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

    private sealed record RequestBody(Guid Id, DateOnly? TerminationDate);

    private sealed record TokenBody(string AccessToken);
}
