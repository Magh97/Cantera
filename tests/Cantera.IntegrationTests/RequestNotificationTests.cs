using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Requests;
using Cantera.Domain.Iam;
using Cantera.Domain.Notifications;
using Cantera.Domain.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-053. The chain talks to the person of the next level: the submission notifies level 1, each
/// approval notifies the level after it, the last approval and a rejection return to the requester,
/// and a scheduled request notifies when the job sends it. Without SMTP every notice waits in the
/// outbox instead of being lost.
/// </summary>
public sealed class RequestNotificationTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";
    private const string Justification =
        "La plaza sostiene una parte concreta del servicio y no puede quedar vacía.";

    private static readonly string[] Responsibilities = ["Sostener el servicio"];

    private readonly PostgresFixture _fixture;

    public RequestNotificationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Each_level_receives_its_notice_and_the_scheduled_send_notifies_when_it_leaves()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var managerEmail = $"notify-manager-{suffix}@login.test";
        var fixedEmail = $"notify-fixed-{suffix}@login.test";
        var directionEmail = $"notify-direction-{suffix}@login.test";
        await _fixture.CreateUserAsync(managerEmail, Password, RoleKeys.Approver);
        var fixedUser = await _fixture.CreateUserAsync(fixedEmail, Password, RoleKeys.Approver);
        await _fixture.CreateUserAsync(directionEmail, Password, RoleKeys.Direction);

        var setup = await SetupAsync(admin, suffix, managerEmail, fixedUser.Id);

        var request = await Created<RequestBody>(admin, "/api/v1/requests", NewRequest(setup));
        await Sent(admin, "POST", $"/api/v1/requests/{request.Id}/submit", new { });

        var afterSubmit = await LogsAsync(request.Id);
        Assert.Contains(afterSubmit, row => row.TemplateKey == "request.submitted" && row.Recipient == managerEmail);

        using var manager = await SignedInAsync(factory, managerEmail);
        await Sent(manager, "POST", $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 1 });
        var afterFirst = await LogsAsync(request.Id);
        Assert.Contains(afterFirst, row => row.TemplateKey == "request.approved" && row.Recipient == fixedEmail);

        using var fixedApprover = await SignedInAsync(factory, fixedEmail);
        await Sent(fixedApprover, "POST", $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 2 });
        var afterSecond = await LogsAsync(request.Id);
        Assert.Contains(afterSecond, row => row.TemplateKey == "request.approved" && row.Recipient == directionEmail);

        using var direction = await SignedInAsync(factory, directionEmail);
        await Sent(direction, "POST", $"/api/v1/requests/{request.Id}/decision",
            new { decision = "approved", level = 3 });
        var afterLast = await LogsAsync(request.Id);
        Assert.Contains(afterLast, row => row.TemplateKey == "request.approved" && row.Recipient == PostgresFixture.LoginEmail);
        Assert.All(afterLast, row => Assert.Equal(NotificationStatus.Pending, row.Status));

        var rejected = await Created<RequestBody>(admin, "/api/v1/requests", NewRequest(setup));
        await Sent(admin, "POST", $"/api/v1/requests/{rejected.Id}/submit", new { });
        await Sent(manager, "POST", $"/api/v1/requests/{rejected.Id}/decision",
            new { decision = "rejected", level = 1, reason = "Falta el sustento del presupuesto." });

        var afterRejection = await LogsAsync(rejected.Id);
        Assert.Contains(afterRejection, row =>
            row.TemplateKey == "request.rejected" && row.Recipient == PostgresFixture.LoginEmail);

        var sendAt = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(4), TimeSpan.Zero);
        var scheduled = await Created<RequestBody>(admin, "/api/v1/requests", NewRequest(setup));
        await Sent(admin, "POST", $"/api/v1/requests/{scheduled.Id}/submit", new { sendAt });
        Assert.Empty(await LogsAsync(scheduled.Id));

        _fixture.Clock.UtcNow = sendAt.AddMinutes(1);

        using (var provider = _fixture.BuildServices())
        {
            await using var scope = provider.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantBinder>().Bind(_fixture.Login.Id);

            var job = scope.ServiceProvider.GetRequiredService<ISendScheduledRequestsJob>();
            Assert.Equal(1, await job.RunAsync(CancellationToken.None));
        }

        var afterJob = await LogsAsync(scheduled.Id);
        Assert.Contains(afterJob, row => row.TemplateKey == "request.submitted" && row.Recipient == managerEmail);
    }

    private async Task<List<NoticeRow>> LogsAsync(Guid requestId)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var rows = await db.NotificationLog.AsNoTracking()
            .Where(row => row.SubjectRef == requestId)
            .Select(row => new NoticeRow(row.TemplateKey, row.Recipient, row.Status))
            .ToListAsync();

        await transaction.CommitAsync();
        return rows;
    }

    private static object NewRequest(Setup setup) => new
    {
        kind = "new",
        positionId = setup.PositionId,
        templateId = setup.TemplateId,
        headcount = 1,
        targetStartDate = "2027-02-01",
        justification = Justification,
        budgetMonthly = "36000.0000",
        fundingSource = "Presupuesto de operación",
    };

    private async Task<Setup> SetupAsync(
        HttpClient admin, string suffix, string managerEmail, Guid fixedUserId)
    {
        var unit = await Created<IdBody>(admin, "/api/v1/org-units", new
        {
            code = $"NT-{suffix}",
            name = $"Unidad {suffix}",
        });
        var parent = await Created<IdBody>(admin, "/api/v1/positions", new
        {
            code = $"NT-{suffix}-DIR",
            title = $"Jefatura {suffix}",
            unitId = unit.Id,
            singleHeadcount = true,
        });
        await Created<IdBody>(admin, "/api/v1/employees", new
        {
            employeeNumber = $"NT-{suffix}-1",
            fullName = $"Jefatura {suffix}",
            workEmail = managerEmail,
            positionId = parent.Id,
            unitId = unit.Id,
            hireDate = "2022-03-01",
        });
        var position = await Created<IdBody>(admin, "/api/v1/positions", new
        {
            code = $"NT-{suffix}-P",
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

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            db.RequestApprovers.Add(new RequestApprover
            {
                TenantId = _fixture.Login.Id,
                UnitId = unit.Id,
                Level = 1,
                UserId = fixedUserId,
                CreatedAt = _fixture.Clock.UtcNow,
            });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        return new Setup(unit.Id, position.Id, template.Id);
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

    private sealed record Setup(Guid UnitId, Guid PositionId, Guid TemplateId);

    private sealed record IdBody(Guid Id);

    private sealed record RequestBody(Guid Id);

    private sealed record NoticeRow(string TemplateKey, string Recipient, NotificationStatus Status);

    private sealed record TokenBody(string AccessToken);
}
