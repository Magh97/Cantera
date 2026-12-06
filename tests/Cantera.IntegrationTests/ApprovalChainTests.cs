using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Iam;
using Cantera.Domain.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-043. A configured approver adds a level between the tenant approver and direction: the chain
/// reports three levels, a level decides only after the previous one, only the person that level
/// names decides, and the last approval closes the request.
/// </summary>
public sealed class ApprovalChainTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";
    private const string Justification =
        "La plaza sostiene una parte concreta del servicio y no puede quedar vacía.";

    private static readonly string[] Responsibilities = ["Sostener el servicio"];

    private readonly PostgresFixture _fixture;

    public ApprovalChainTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_configured_chain_decides_in_order_and_the_last_level_approves()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var fixedEmail = $"fixed-{suffix}@login.test";
        var firstEmail = $"first-{suffix}@login.test";
        var directionEmail = $"direction-{suffix}@login.test";

        var fixedUser = await _fixture.CreateUserAsync(fixedEmail, Password, RoleKeys.Approver);
        await _fixture.CreateUserAsync(firstEmail, Password, RoleKeys.Approver);
        await _fixture.CreateUserAsync(directionEmail, Password, RoleKeys.Direction);

        var setup = await SetupAsync(admin, suffix, firstEmail);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            db.RequestApprovers.Add(new RequestApprover
            {
                TenantId = _fixture.Login.Id,
                UnitId = setup.UnitId,
                Level = 1,
                UserId = fixedUser.Id,
                CreatedAt = _fixture.Clock.UtcNow,
            });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var request = await Created<RequestBody>(admin, "/api/v1/requests", new
        {
            kind = "new",
            positionId = setup.PositionId,
            templateId = setup.TemplateId,
            headcount = 1,
            targetStartDate = "2027-02-01",
            justification = Justification,
            budgetMonthly = "36000.0000",
            fundingSource = "Presupuesto de operación",
        });

        await Sent(admin, "POST", $"/api/v1/requests/{request.Id}/submit", new { });

        var detail = await admin.GetFromJsonAsync<DetailBody>(
            $"/api/v1/requests/{request.Id}", CancellationToken.None);
        Assert.NotNull(detail);
        Assert.Equal([1, 2, 3], detail.Chain.Select(row => row.Level).ToArray());
        Assert.Equal("manager", detail.Chain[0].Basis);
        Assert.Equal("fixed", detail.Chain[1].Basis);
        Assert.Equal(fixedUser.FullName, detail.Chain[1].Name);
        Assert.Equal("direction", detail.Chain[2].Basis);

        using var direction = await SignedInAsync(factory, directionEmail);
        var skipped = await direction.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 3 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, skipped.StatusCode);
        Assert.Equal("APPROVAL_OUT_OF_ORDER", (await Error(skipped)).Code);

        using var first = await SignedInAsync(factory, firstEmail);
        var firstDecision = await first.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 1 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, firstDecision.StatusCode);
        Assert.Equal("pending_approval", (await Body(firstDecision)).Status);

        var wrongPerson = await direction.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 2 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, wrongPerson.StatusCode);

        using var fixedApprover = await SignedInAsync(factory, fixedEmail);
        var secondDecision = await fixedApprover.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 2 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, secondDecision.StatusCode);
        Assert.Equal("pending_approval", (await Body(secondDecision)).Status);

        var lastDecision = await direction.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 3 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, lastDecision.StatusCode);
        Assert.Equal("approved", (await Body(lastDecision)).Status);

        var done = await admin.GetFromJsonAsync<DetailBody>(
            $"/api/v1/requests/{request.Id}", CancellationToken.None);
        Assert.Equal(3, done!.Approvals.Count);
        Assert.Equal([1, 2, 3], done.Approvals.Select(row => row.Level).ToArray());
    }

    private static async Task Sent(HttpClient client, string method, string path, object body)
    {
        var response = await client.SendAsync(
            new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(body) },
            CancellationToken.None);
        var content = await response.Content.ReadAsStringAsync(CancellationToken.None);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {response.StatusCode} {content}");
    }

    private static async Task<RequestBody> Body(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<DetailBody>(CancellationToken.None))!.Request;

    private static async Task<ErrorBody> Error(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!;

    private static async Task<Setup> SetupAsync(HttpClient admin, string suffix, string managerEmail)
    {
        var unit = await Created<IdBody>(admin, "/api/v1/org-units", new
        {
            code = $"CH-{suffix}",
            name = $"Unidad {suffix}",
        });
        var parent = await Created<IdBody>(admin, "/api/v1/positions", new
        {
            code = $"CH-{suffix}-DIR",
            title = $"Jefatura {suffix}",
            unitId = unit.Id,
            singleHeadcount = true,
        });
        await Created<IdBody>(admin, "/api/v1/employees", new
        {
            employeeNumber = $"CH-{suffix}-1",
            fullName = $"Jefatura {suffix}",
            workEmail = managerEmail,
            positionId = parent.Id,
            unitId = unit.Id,
            hireDate = "2022-03-01",
        });
        var position = await Created<IdBody>(admin, "/api/v1/positions", new
        {
            code = $"CH-{suffix}-P",
            title = $"Puesto {suffix}",
            unitId = unit.Id,
            parentPositionId = parent.Id,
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

        return new Setup(unit.Id, position.Id, template.Id);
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

    private sealed record Setup(Guid UnitId, Guid PositionId, Guid TemplateId);

    private sealed record IdBody(Guid Id);

    private sealed record DetailBody(
        RequestBody Request,
        List<ApprovalBody> Approvals,
        List<ExpectedBody> Chain);

    private sealed record RequestBody(Guid Id, string Kind, string Status);

    private sealed record ApprovalBody(short Level, string Decision);

    private sealed record ExpectedBody(short Level, string Basis, string Name);

    private sealed record ErrorBody(string Code);

    private sealed record TokenBody(string AccessToken);
}
