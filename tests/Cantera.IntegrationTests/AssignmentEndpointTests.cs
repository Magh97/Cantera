using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Iam;
using Cantera.Domain.Requests;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-007. Only an approved request is assigned, only to an active recruiter, and only by the
/// Gerente de RH, Dirección or an administrator. Reassignment closes the previous row and keeps the
/// history; the recruiter cannot assign.
/// </summary>
public sealed class AssignmentEndpointTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly string[] OneResponsibility = ["Atender la operación"];

    private readonly PostgresFixture _fixture;

    public AssignmentEndpointTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_rh_manager_assigns_and_reassigns_and_the_recruiter_cannot()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var unit = await UnitAsync(admin, $"asg-{suffix}");
        var position = await PositionAsync(admin, $"asg-pos-{suffix}", unit);
        var template = await TemplateAsync(admin, $"asg-tpl-{suffix}", position);

        var created = await admin.PostAsJsonAsync("/api/v1/requests", new
        {
            kind = "new",
            positionId = position,
            templateId = template,
            headcount = 1,
            justification = "Crecimiento de la operación para el siguiente trimestre",
            budgetMonthly = "30000.0000",
            fundingSource = "Presupuesto de operación",
        }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var request = await created.Content.ReadFromJsonAsync<IdBody>(CancellationToken.None);
        await ApproveAsync(request!.Id);

        var first = await _fixture.CreateUserAsync($"asg-first-{suffix}@login.test", Password, RoleKeys.Recruiter);
        var second = await _fixture.CreateUserAsync($"asg-second-{suffix}@login.test", Password, RoleKeys.Recruiter);
        await _fixture.CreateUserAsync($"asg-manager-{suffix}@login.test", Password, RoleKeys.RhManager);

        using var manager = await SignedInAsync(factory, $"asg-manager-{suffix}@login.test");

        var queue = await manager.GetFromJsonAsync<List<QueueBody>>("/api/v1/assignments/queue", CancellationToken.None);
        Assert.Contains(queue!, row => row.RequestId == request.Id);

        var recruiters = await manager.GetFromJsonAsync<List<RecruiterBody>>(
            "/api/v1/assignments/recruiters", CancellationToken.None);
        Assert.Contains(recruiters!, row => row.Id == first.Id);

        var assigned = await manager.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/assignment",
            new { recruiterUserId = first.Id, reason = "Carga del equipo" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        var view = await assigned.Content.ReadFromJsonAsync<AssignmentBody>(CancellationToken.None);
        Assert.Equal(first.Id, view!.RecruiterUserId);

        var reassigned = await manager.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/assignment",
            new { recruiterUserId = second.Id, reason = "Cambio de cartera" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, reassigned.StatusCode);
        var secondView = await reassigned.Content.ReadFromJsonAsync<AssignmentBody>(CancellationToken.None);
        Assert.Equal(second.Id, secondView!.RecruiterUserId);

        var timeline = await manager.GetFromJsonAsync<List<TimelineBody>>(
            $"/api/v1/requests/{request.Id}/timeline", CancellationToken.None);

        Assert.NotNull(timeline);
        Assert.Equal(2, timeline.Count);
        Assert.Equal("assigned", timeline[0].Action);
        Assert.Equal("reassigned", timeline[1].Action);
        Assert.NotNull(timeline[0].ActorId);
        Assert.NotNull(timeline[1].ActorId);
        Assert.Equal(
            "Carga del equipo",
            timeline[0].Data!.Value.GetProperty("reason").GetString());
        Assert.Equal(
            "Cambio de cartera",
            timeline[1].Data!.Value.GetProperty("reason").GetString());
        Assert.Equal(
            first.Id,
            timeline[0].Data!.Value.GetProperty("recruiterUserId").GetGuid());
        Assert.Equal(
            second.Id,
            timeline[1].Data!.Value.GetProperty("recruiterUserId").GetGuid());

        var load = await manager.GetFromJsonAsync<List<LoadBody>>("/api/v1/assignments/load", CancellationToken.None);
        var secondLoad = load!.Single(row => row.UserId == second.Id);
        Assert.Equal(1, secondLoad.Assigned);

        var emptyQueue = await manager.GetFromJsonAsync<List<QueueBody>>("/api/v1/assignments/queue", CancellationToken.None);
        Assert.DoesNotContain(emptyQueue!, row => row.RequestId == request.Id);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var rows = await db.RequestAssignments
                .Where(assignment => assignment.RequestId == request.Id)
                .OrderBy(assignment => assignment.AssignedAt)
                .ToListAsync();

            Assert.Equal(2, rows.Count);
            Assert.False(rows[0].Active);
            Assert.NotNull(rows[0].EndedAt);
            Assert.True(rows[1].Active);
            await transaction.CommitAsync();
        }

        using var recruiter = await SignedInAsync(factory, first.Email);
        var refused = await recruiter.PostAsJsonAsync(
            $"/api/v1/requests/{request.Id}/assignment",
            new { recruiterUserId = first.Id },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    private async Task ApproveAsync(Guid requestId)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        var request = await db.HeadcountRequests.SingleAsync(candidate => candidate.Id == requestId);
        request.Status = RequestStatus.Approved;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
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
            new { code, title = $"Puesto {code}", unitId, singleHeadcount = false },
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

    private sealed record IdBody(Guid Id);

    private sealed record AssignmentBody(Guid Id, Guid RequestId, Guid RecruiterUserId);

    private sealed record QueueBody(Guid RequestId, Guid UnitId, string UnitName, string PositionTitle);

    private sealed record RecruiterBody(Guid Id, string Email, string FullName);

    private sealed record LoadBody(Guid UserId, string Email, string FullName, int Assigned, int Overdue);

    private sealed record TimelineBody(Guid Id, string Action, Guid? ActorId, System.Text.Json.JsonElement? Data);

    private sealed record TokenBody(string AccessToken);
}
