using Cantera.Domain.Iam;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-030. The criterion is one line — the second level before the first returns
/// APPROVAL_OUT_OF_ORDER and writes no row — and the rest proves the chain is real: level 1 is the
/// holder of the parent position resolved by email, level 2 is the direction role, both decide
/// once, the trail keeps the order, and the audit entry accompanies each decision.
/// </summary>
public sealed class ApprovalEndpointTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly string[] OneResponsibility = ["Atender la operación"];

    private static readonly string Justification =
        "Crecimiento de la operación en el corredor norte para el segundo trimestre del año";

    private readonly PostgresFixture _fixture;

    public ApprovalEndpointTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_request_walks_both_levels_and_rejects_out_of_order_without_writing()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, position, _) = await RequestSetupAsync(factory, "APPR");
        var request = await NewRequestAsync(client, position);

        var submitted = await client.PostAsJsonAsync($"/api/v1/requests/{request}/submit", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);

        var direction = await ClientAsync(factory, RoleKeys.Direction);

        // The criterion: level 2 before level 1 is refused, and nothing is written.
        var outOfOrder = await direction.PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "approved", level = 2 },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, outOfOrder.StatusCode);
        var refused = await outOfOrder.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("APPROVAL_OUT_OF_ORDER", refused!.Code);

        var afterRefusal = await client.GetFromJsonAsync<DetailBody>($"/api/v1/requests/{request}", CancellationToken.None);
        Assert.Empty(afterRefusal!.Approvals);

        // Level 1: the holder of the parent position, recognized by the account's email.
        var manager = await ClientAsync(factory, RoleKeys.Requester, ManagerEmail);
        var first = await manager.PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "approved", level = 1 },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var half = await first.Content.ReadFromJsonAsync<DetailBody>(CancellationToken.None);
        Assert.Equal("pending_approval", half!.Request.Status);
        Assert.Single(half.Approvals);
        Assert.Equal((short)1, half.Approvals[0].Level);
        Assert.Equal("manager", half.Approvals[0].RoleAtDecision);

        var second = await direction.PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "approved", level = 2 },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var done = await second.Content.ReadFromJsonAsync<DetailBody>(CancellationToken.None);
        Assert.Equal("approved", done!.Request.Status);
        Assert.Equal(2, done.Approvals.Count);
        Assert.Equal(new[] { (short)1, (short)2 }, done.Approvals.Select(approval => approval.Level).ToArray());
        Assert.Equal("direction", done.Approvals[1].RoleAtDecision);

        var audit = await DecisionsAuditedAsync(request);
        Assert.Equal(2, audit);
    }

    [Fact]
    public async Task Somebody_who_is_not_the_resolved_approver_cannot_decide()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, position, _) = await RequestSetupAsync(factory, "APPS");
        var request = await NewRequestAsync(client, position);
        (await client.PostAsJsonAsync($"/api/v1/requests/{request}/submit", new { }, CancellationToken.None)).EnsureSuccessStatusCode();

        var stranger = await ClientAsync(factory, RoleKeys.Recruiter);

        var refused = await stranger.PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "approved", level = 1 },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("FORBIDDEN", body!.Code);

        var detail = await client.GetFromJsonAsync<DetailBody>($"/api/v1/requests/{request}", CancellationToken.None);
        Assert.Empty(detail!.Approvals);
    }

    [Fact]
    public async Task A_rejection_needs_a_reason_and_closes_the_request()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, position, _) = await RequestSetupAsync(factory, "APPRJ");
        var request = await NewRequestAsync(client, position);
        (await client.PostAsJsonAsync($"/api/v1/requests/{request}/submit", new { }, CancellationToken.None)).EnsureSuccessStatusCode();

        var manager = await ClientAsync(factory, RoleKeys.Requester, ManagerEmail);

        var tooShort = await manager.PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "rejected", level = 1, reason = "muy corto" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooShort.StatusCode);
        Assert.Equal(
            "REJECTION_REASON_REQUIRED",
            (await tooShort.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Code);

        var rejected = await manager.PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "rejected", level = 1, reason = "El presupuesto está congelado hasta marzo" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var body = await rejected.Content.ReadFromJsonAsync<DetailBody>(CancellationToken.None);
        Assert.Equal("rejected", body!.Request.Status);
        Assert.Equal("El presupuesto está congelado hasta marzo", body.Approvals[0].Reason);

        // A rejected request takes no further decisions this round.
        var again = await manager.PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "approved", level = 1 },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Submitting_a_draft_freezes_it_and_a_second_submit_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, position, _) = await RequestSetupAsync(factory, "APPSUB");
        var request = await NewRequestAsync(client, position);

        var first = await client.PostAsJsonAsync($"/api/v1/requests/{request}/submit", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(
            "pending_approval",
            (await first.Content.ReadFromJsonAsync<RequestBody>(CancellationToken.None))!.Status);

        // Frozen means the fields read the same before and after; the only thing that moved is state,
        // and there is no route that could edit them while the request waits for a signature.
        var detail = await client.GetFromJsonAsync<DetailBody>($"/api/v1/requests/{request}", CancellationToken.None);
        Assert.Equal(Justification, detail!.Request.Justification);
        Assert.Equal("25000.0000", detail.Request.BudgetMonthly);
        Assert.Equal(position, detail.Request.PositionId);

        var second = await client.PostAsJsonAsync($"/api/v1/requests/{request}/submit", new { }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(
            "REQUEST_STATE_INVALID",
            (await second.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Code);
    }

    [Fact]
    public async Task A_position_reports_the_holder_of_its_parent_and_a_root_the_tenant_approver()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, position, _) = await RequestSetupAsync(factory, "APPMGR");

        var positions = await client.GetFromJsonAsync<List<PositionBody>>("/api/v1/positions", CancellationToken.None);
        Assert.NotNull(positions);

        var child = positions.Single(candidate => candidate.Id == position);
        Assert.Equal("manager", child.Manager!.Basis);
        Assert.Equal(ManagerEmail, child.Manager.Email);
        Assert.NotNull(child.Manager.EmployeeId);

        var parent = positions.Single(candidate => candidate.Id == child.ParentPositionId);
        Assert.Equal("approver", parent.Manager!.Basis);
        Assert.False(string.IsNullOrWhiteSpace(parent.Manager.Name));
    }

    [Fact]
    public async Task A_rejection_is_reopened_by_a_resubmission_in_a_new_round()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, position, _) = await RequestSetupAsync(factory, "APRRD");
        var request = await NewRequestAsync(client, position);
        (await client.PostAsJsonAsync($"/api/v1/requests/{request}/submit", new { }, CancellationToken.None)).EnsureSuccessStatusCode();

        var manager = await ClientAsync(factory, RoleKeys.Requester, ManagerEmail);
        var rejection = await manager.PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "rejected", level = 1, reason = "Falta el análisis de carga de trabajo" },
            CancellationToken.None);
        rejection.EnsureSuccessStatusCode();

        var again = await client.PostAsJsonAsync($"/api/v1/requests/{request}/submit", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);

        var reopened = await again.Content.ReadFromJsonAsync<RequestBody>(CancellationToken.None);
        Assert.Equal("pending_approval", reopened!.Status);
        Assert.Equal(2, reopened.ApprovalRound);

        // Round 1 stays exactly as it was: one rejection, by the manager, with its reason.
        var detail = await client.GetFromJsonAsync<DetailBody>($"/api/v1/requests/{request}", CancellationToken.None);
        var firstRound = Assert.Single(detail!.Approvals, approval => approval.Round == 1);
        Assert.Equal("rejected", firstRound.Decision);
        Assert.Equal("Falta el análisis de carga de trabajo", firstRound.Reason);

        // And the order starts over: the second level cannot jump in before level 1 of round 2.
        var direction = await ClientAsync(factory, RoleKeys.Direction);
        var tooEarly = await direction.PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "approved", level = 2 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);
        Assert.Equal(
            "APPROVAL_OUT_OF_ORDER",
            (await tooEarly.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Code);

        (await manager.PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "approved", level = 1 },
            CancellationToken.None)).EnsureSuccessStatusCode();

        var closed = await direction.PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "approved", level = 2 },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        var finished = await closed.Content.ReadFromJsonAsync<DetailBody>(CancellationToken.None);
        Assert.Equal("approved", finished!.Request.Status);
        Assert.Equal(3, finished.Approvals.Count);
        Assert.Equal(new[] { (short)1, (short)2, (short)2 }, finished.Approvals.Select(approval => approval.Round).ToArray());
    }

    [Fact]
    public async Task Cancelling_needs_the_requester_a_reason_and_an_unconverted_request()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, position, _) = await RequestSetupAsync(factory, "APRCAN");
        var request = await NewRequestAsync(client, position);
        (await client.PostAsJsonAsync($"/api/v1/requests/{request}/submit", new { }, CancellationToken.None)).EnsureSuccessStatusCode();

        var manager = await ClientAsync(factory, RoleKeys.Requester, ManagerEmail);
        (await manager.PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "approved", level = 1 },
            CancellationToken.None)).EnsureSuccessStatusCode();
        (await (await ClientAsync(factory, RoleKeys.Direction)).PostAsJsonAsync(
            $"/api/v1/requests/{request}/decision",
            new { decision = "approved", level = 2 },
            CancellationToken.None)).EnsureSuccessStatusCode();

        // An administrator may withdraw anybody's request, so the first one succeeds.
        var administrator = await ClientAsync(factory, RoleKeys.Administrator);
        var byAdministrator = await administrator.PostAsJsonAsync(
            $"/api/v1/requests/{request}/cancel",
            new { reason = "Ya no lo necesitamos" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, byAdministrator.StatusCode);
        Assert.Equal("cancelled", (await byAdministrator.Content.ReadFromJsonAsync<RequestBody>(CancellationToken.None))!.Status);

        var second = await NewRequestAsync(client, position);
        (await client.PostAsJsonAsync($"/api/v1/requests/{second}/submit", new { }, CancellationToken.None)).EnsureSuccessStatusCode();

        // A recruiter who did not raise it cannot: cancelling somebody else's ask erases their
        // argument from the record.
        var outsider = await ClientAsync(factory, RoleKeys.Recruiter);
        var forbidden = await outsider.PostAsJsonAsync(
            $"/api/v1/requests/{second}/cancel",
            new { reason = "Yo no la levanté" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var withoutReason = await client.PostAsJsonAsync(
            $"/api/v1/requests/{second}/cancel",
            new { reason = "  " },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, withoutReason.StatusCode);
        Assert.Equal("reason", (await withoutReason.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Field);

        var cancelled = await client.PostAsJsonAsync(
            $"/api/v1/requests/{second}/cancel",
            new { reason = "La dirección cambió de plan para el trimestre" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        var body = await cancelled.Content.ReadFromJsonAsync<RequestBody>(CancellationToken.None);
        Assert.Equal("cancelled", body!.Status);

        // A cancelled request takes no decisions.
        var afterCancel = await manager.PostAsJsonAsync(
            $"/api/v1/requests/{second}/decision",
            new { decision = "approved", level = 1 },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, afterCancel.StatusCode);
    }

    private static string ManagerEmail => "jefe@login.test";

    /// <summary>
    /// One unit, a root position with a holder who has an account, a child position, and a template
    /// for the child. The holder's work email is the account the level-1 decision signs in with.
    /// </summary>
    private async Task<(HttpClient Client, Guid Position, Guid Unit)> RequestSetupAsync(
        CanteraApiFactory factory, string prefix)
    {
        var client = await ClientAsync(factory, RoleKeys.Recruiter);
        var unit = await UnitAsync(client, prefix);
        var root = await PositionAsync(client, $"{prefix}-ROOT", unit, parent: null);
        var child = await PositionAsync(client, $"{prefix}-CHILD", unit, parent: root);

        await EmployeeAsync(client, $"{prefix}-BOSS", root, unit, ManagerEmail);
        await TemplateAsync(client, prefix, child);

        return (client, child, unit);
    }

    private static async Task<Guid> NewRequestAsync(HttpClient client, Guid position)
    {
        var templates = await client.GetFromJsonAsync<List<TemplateBody>>("/api/v1/job-templates", CancellationToken.None);
        var template = templates!.Last(candidate => candidate.PositionId == position && candidate.Active);

        var created = await client.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "new",
            positionId = position,
            templateId = template.Id,
            justification = Justification,
            budgetMonthly = "25000.0000",
            fundingSource = "Presupuesto de operación",
        }, CancellationToken.None);

        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private async Task<int> DecisionsAuditedAsync(Guid requestId)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        return await db.AuditLog
            .AsNoTracking()
            .CountAsync(entry =>
                entry.Entity == "headcount_request"
                && entry.EntityId == requestId
                && (entry.Action == "approve" || entry.Action == "reject"));
    }

    private async Task<HttpClient> ClientAsync(CanteraApiFactory factory, string roleKey, string? email = null)
    {
        var address = email ?? $"apr-{Guid.NewGuid():N}"[..18] + "@login.test";

        if (await _fixture.ReadUserAsync(address) is null)
        {
            await _fixture.CreateUserAsync(address, Password, roleKey);
        }

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await TokenAsync(client, address));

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

    private static async Task<Guid> PositionAsync(HttpClient client, string code, Guid unitId, Guid? parent)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code, title = $"Puesto {code}", unitId, singleHeadcount = false, parentPositionId = parent },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task<Guid> EmployeeAsync(
        HttpClient client, string number, Guid positionId, Guid unitId, string email)
    {
        var response = await client.PostAsJsonAsync("/api/v1/employees", new
        {
            employeeNumber = number,
            fullName = $"Persona {number}",
            workEmail = email,
            positionId,
            unitId,
            hireDate = "2023-01-09",
        }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None))!.Id;
    }

    private static async Task TemplateAsync(HttpClient client, string name, Guid positionId)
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
    }

    private sealed record IdBody(Guid Id);

    private sealed record TokenBody(string AccessToken, string RefreshToken, int ExpiresIn);

    private sealed record TemplateBody(Guid Id, Guid PositionId, bool Active);

    private sealed record RequestBody(
        Guid Id,
        string Status,
        string Kind,
        string Justification,
        string BudgetMonthly,
        Guid PositionId,
        short ApprovalRound);

    private sealed record ApprovalBody(short Round, short Level, string Decision, string? Reason, string RoleAtDecision);

    private sealed record DetailBody(RequestBody Request, List<ApprovalBody> Approvals, List<object> Chain);

    private sealed record ManagerBody(string Basis, Guid? EmployeeId, string? Email, string Name);

    private sealed record PositionBody(Guid Id, string Code, Guid? ParentPositionId, ManagerBody? Manager);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
