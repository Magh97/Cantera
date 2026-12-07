using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Notifications;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-084, V2-086 and V2-088. The centre belongs to its account, the catalogue decides the channels,
/// and the retention pass removes the read notices and the delivered mails while keeping pending.
/// </summary>
public sealed class NotificationCenterTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public NotificationCenterTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_centre_counts_reads_and_never_shows_another_account()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var owner = await _fixture.CreateUserAsync($"center-{suffix}@login.test", Password);
        var other = await _fixture.CreateUserAsync($"center-other-{suffix}@login.test", Password);
        var requestId = Guid.NewGuid();

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            db.InAppNotifications.AddRange(
                new InAppNotification
                {
                    TenantId = _fixture.Login.Id,
                    UserId = owner.Id,
                    TemplateKey = "request.approved",
                    SubjectRef = requestId,
                    CreatedAt = _fixture.Clock.UtcNow,
                },
                new InAppNotification
                {
                    TenantId = _fixture.Login.Id,
                    UserId = owner.Id,
                    TemplateKey = "finalist.proposed",
                    CreatedAt = _fixture.Clock.UtcNow.AddMinutes(-1),
                });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        using var factory = new CanteraApiFactory(_fixture);
        using var client = await SignedInAsync(factory, owner.Email);
        var inbox = await client.GetFromJsonAsync<InboxBody>(
            "/api/v1/in-app-notifications", CancellationToken.None);
        Assert.Equal(2, inbox!.Unread);
        Assert.Equal(2, inbox.Items.Count);
        Assert.Contains("/solicitudes/", inbox.Items[0].Link);
        Assert.Equal("Solicitud aprobada", inbox.Items[0].Label);

        var count = await client.GetFromJsonAsync<CountBody>(
            "/api/v1/in-app-notifications/unread-count", CancellationToken.None);
        Assert.Equal(2, count!.Count);

        var first = inbox.Items[0].Id;
        var read = await client.PostAsync($"/api/v1/in-app-notifications/{first}/read", null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        count = await client.GetFromJsonAsync<CountBody>(
            "/api/v1/in-app-notifications/unread-count", CancellationToken.None);
        Assert.Equal(1, count!.Count);

        using var otherClient = await SignedInAsync(factory, other.Email);
        var foreign = await otherClient.PostAsync(
            $"/api/v1/in-app-notifications/{first}/read", null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);

        var all = await client.PostAsync(
            "/api/v1/in-app-notifications/read-all", null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, all.StatusCode);

        count = await client.GetFromJsonAsync<CountBody>(
            "/api/v1/in-app-notifications/unread-count", CancellationToken.None);
        Assert.Equal(0, count!.Count);
    }

    [Fact]
    public async Task The_catalogue_lists_the_events_and_only_rh_changes_the_channels()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var events = await admin.GetFromJsonAsync<List<EventBody>>(
            "/api/v1/notification-events", CancellationToken.None);
        Assert.Contains(events!, row => row.Key == "finalist.proposed");

        var update = await admin.PatchAsJsonAsync(
            "/api/v1/notification-events/finalist.proposed",
            new { inApp = true, email = true, active = true },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<EventBody>(CancellationToken.None);
        Assert.True(updated!.Email);

        var email = $"center-recruiter-{Guid.NewGuid().ToString("N")[..6]}@login.test";
        await _fixture.CreateUserAsync(email, Password, Cantera.Domain.Iam.RoleKeys.Recruiter);
        using var recruiter = await SignedInAsync(factory, email);

        var denied = await recruiter.GetAsync("/api/v1/notification-events", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task The_retention_pass_removes_read_notices_and_delivered_mails()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var owner = await _fixture.CreateUserAsync($"retention-{suffix}@login.test", Password);
        var now = _fixture.Clock.UtcNow;

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var oldNotice = new InAppNotification
        {
            TenantId = _fixture.Login.Id,
            UserId = owner.Id,
            TemplateKey = "request.approved",
            CreatedAt = now.AddDays(-40),
            ReadAt = now.AddDays(-39),
        };

        var oldMail = new Domain.Notifications.NotificationLog
        {
            TenantId = _fixture.Login.Id,
            TemplateKey = "request.approved",
            Recipient = owner.Email,
            Status = Domain.Notifications.NotificationStatus.Sent,
        };

        var pending = new Domain.Notifications.NotificationLog
        {
            TenantId = _fixture.Login.Id,
            TemplateKey = "request.approved",
            Recipient = owner.Email,
            Status = Domain.Notifications.NotificationStatus.Pending,
        };

        db.InAppNotifications.Add(oldNotice);
        db.NotificationLog.AddRange(oldMail, pending);
        await db.SaveChangesAsync();

        // The mail row stamps its own creation; the pass is tested by backdating that stamp.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"update notification_log set created_at = {now.AddDays(-40)} where id = {oldMail.Id}");

        await transaction.CommitAsync();

        await using (var jobDb = _fixture.CreateContext())
        {
            var tenant = new CurrentTenant();
            tenant.Bind(_fixture.Login.Id);
            var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Notifications:RetentionDays"] = "30",
                })
                .Build();

            var job = new EfPurgeNotificationsJob(jobDb, tenant, configuration, _fixture.Clock);
            var removed = await job.RunAsync(CancellationToken.None);
            Assert.Equal(2, removed);
        }

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Login.Id);

        Assert.False(await read.InAppNotifications.AsNoTracking().AnyAsync(row => row.Id == oldNotice.Id));
        Assert.False(await read.NotificationLog.AsNoTracking().AnyAsync(row => row.Id == oldMail.Id));
        Assert.True(await read.NotificationLog.AsNoTracking().AnyAsync(row => row.Id == pending.Id));

        await readTransaction.CommitAsync();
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

    private sealed record InboxBody(int Unread, List<NoticeBody> Items);

    private sealed record NoticeBody(Guid Id, string Label, string? Link, DateTimeOffset? ReadAt);

    private sealed record CountBody(int Count);

    private sealed record EventBody(string Key, string Label, bool InApp, bool Email, bool Active);

    private sealed record TokenBody(string AccessToken);
}
