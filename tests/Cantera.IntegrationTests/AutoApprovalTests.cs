using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-044. A request whose position has no manager does not wait for the tenant approver: level 1 is
/// recorded as an automatic approval with no actor, the trail shows it, and the chain moves to the
/// next level while the inbox never offers the automatic level.
/// </summary>
public sealed class AutoApprovalTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";
    private const string Justification =
        "La plaza sostiene una parte concreta del servicio y no puede quedar vacía.";

    private static readonly string[] Responsibilities = ["Sostener el servicio"];

    private readonly PostgresFixture _fixture;

    public AutoApprovalTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_level_with_nobody_approves_itself_and_never_reaches_the_inbox()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var approverEmail = $"auto-approver-{suffix}@login.test";
        var directionEmail = $"auto-direction-{suffix}@login.test";
        await _fixture.CreateUserAsync(approverEmail, Password, RoleKeys.Approver);
        await _fixture.CreateUserAsync(directionEmail, Password, RoleKeys.Direction);

        var setup = await SetupAsync(admin, suffix);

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

        var submitted = await admin.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/submit", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);

        var detail = await admin.GetFromJsonAsync<DetailBody>(
            $"/api/v1/requests/{request.Id}", CancellationToken.None);
        Assert.NotNull(detail);
        Assert.Equal("pending_approval", detail.Request.Status);
        Assert.Equal("automatic", detail.Chain[0].Basis);
        Assert.Equal(2, detail.Chain.Count);

        var automatic = Assert.Single(detail.Approvals);
        Assert.Equal(1, automatic.Level);
        Assert.Equal("approved", automatic.Decision);
        Assert.Null(automatic.ActorId);
        Assert.Null(automatic.ActorName);
        Assert.Equal("automatic", automatic.RoleAtDecision);

        using var approver = await SignedInAsync(factory, approverEmail);
        var inbox = await approver.GetFromJsonAsync<List<InboxBody>>(
            "/api/v1/requests?awaitingMe=true", CancellationToken.None);
        Assert.DoesNotContain(inbox!, row => row.Request.Id == request.Id);

        var automaticDecision = await approver.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 1 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, automaticDecision.StatusCode);

        using var direction = await SignedInAsync(factory, directionEmail);
        var directionInbox = await direction.GetFromJsonAsync<List<InboxBody>>(
            "/api/v1/requests?awaitingMe=true", CancellationToken.None);
        Assert.Contains(directionInbox!, row => row.Request.Id == request.Id);
        Assert.Equal(2, (int)directionInbox!.Single(row => row.Request.Id == request.Id).Level!.Value);

        var decided = await direction.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 2 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, decided.StatusCode);

        var done = await admin.GetFromJsonAsync<DetailBody>(
            $"/api/v1/requests/{request.Id}", CancellationToken.None);
        Assert.Equal("approved", done!.Request.Status);
        Assert.Equal(2, done.Approvals.Count);
    }

    private static async Task<Setup> SetupAsync(HttpClient admin, string suffix)
    {
        var unit = await Created<IdBody>(admin, "/api/v1/org-units", new
        {
            code = $"AU-{suffix}",
            name = $"Unidad {suffix}",
        });
        var position = await Created<IdBody>(admin, "/api/v1/positions", new
        {
            code = $"AU-{suffix}-P",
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

    private sealed record InboxBody(RequestBody Request, short? Level);

    private sealed record RequestBody(Guid Id, string Kind, string Status);

    private sealed record ApprovalBody(
        short Level,
        string Decision,
        Guid? ActorId,
        string? ActorName,
        string RoleAtDecision);

    private sealed record ExpectedBody(short Level, string Basis, string Name);

    private sealed record TokenBody(string AccessToken);
}
