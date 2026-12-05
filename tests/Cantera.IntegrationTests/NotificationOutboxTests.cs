using Cantera.Application.Notifications;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Cantera.Domain.Notifications;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-106, NOT-02, NOT-04 and NOT-05. A pending row is sent once and marked; a failure keeps the
/// attempt and the detail and retries up to three; a missing template is skipped; the log filters
/// by status; and a row past its limit refuses one more try.
/// </summary>
public sealed class NotificationOutboxTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public NotificationOutboxTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_pending_row_is_sent_and_marked()
    {
        var key = await TemplateAsync("test.outbox." + Guid.NewGuid().ToString("N")[..10]);
        var id = await QueueAsync(key);
        await using var db = _fixture.CreateContext();
        var mailer = new FakeMailer();

        var processed = await Outbox(db, mailer, new FakeSettings()).DispatchAsync(CancellationToken.None);

        Assert.True(processed >= 1);
        Assert.Contains(mailer.Sent, mail => mail.Subject == "Hola Lucía");

        var row = await ReadAsync(id);
        Assert.Equal(NotificationStatus.Sent, row.Status);
        Assert.NotNull(row.SentAt);
        Assert.Null(row.ErrorDetail);
    }

    [Fact]
    public async Task A_failure_keeps_the_attempt_and_stops_at_three()
    {
        var key = await TemplateAsync("test.outbox." + Guid.NewGuid().ToString("N")[..10]);
        var id = await QueueAsync(key);
        var mailer = new FakeMailer { Fail = true };

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await using var db = _fixture.CreateContext();
            await Outbox(db, mailer, new FakeSettings()).DispatchAsync(CancellationToken.None);

            var row = await ReadAsync(id);
            Assert.Equal(NotificationStatus.Failed, row.Status);
            Assert.Equal((short)attempt, row.Attempts);
            Assert.False(string.IsNullOrWhiteSpace(row.ErrorDetail));
        }

        await using (var db = _fixture.CreateContext())
        {
            var processed = await Outbox(db, mailer, new FakeSettings()).DispatchAsync(CancellationToken.None);
            Assert.Equal(0, processed);
        }

        await using (var db = _fixture.CreateContext())
        {
            var refusal = await Assert.ThrowsAsync<DomainException>(() =>
                Outbox(db, mailer, new FakeSettings()).RetryAsync(id, CancellationToken.None));

            Assert.Equal(ErrorCodes.RetryLimitReached, refusal.Code);
        }
    }

    [Fact]
    public async Task A_missing_template_is_skipped()
    {
        var id = await QueueAsync("test.outbox.missing." + Guid.NewGuid().ToString("N")[..8]);
        await using var db = _fixture.CreateContext();

        await Outbox(db, new FakeMailer(), new FakeSettings()).DispatchAsync(CancellationToken.None);

        var row = await ReadAsync(id);
        Assert.Equal(NotificationStatus.Skipped, row.Status);
        Assert.Contains("not active", row.ErrorDetail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_log_filters_by_status()
    {
        var key = await TemplateAsync("test.outbox." + Guid.NewGuid().ToString("N")[..10]);
        var sent = await QueueAsync(key, NotificationStatus.Sent);
        var failed = await QueueAsync(key, NotificationStatus.Failed);

        await using var db = _fixture.CreateContext();
        var outbox = Outbox(db, new FakeMailer(), new FakeSettings());

        var sentRows = await outbox.ListAsync("sent", CancellationToken.None);
        Assert.Contains(sentRows, row => row.Id == sent);
        Assert.DoesNotContain(sentRows, row => row.Id == failed);

        var failedRows = await outbox.ListAsync("failed", CancellationToken.None);
        Assert.Contains(failedRows, row => row.Id == failed);
        Assert.DoesNotContain(failedRows, row => row.Id == sent);
    }

    [Fact]
    public async Task A_stage_specific_rejection_falls_back_to_the_general_template()
    {
        await EnsureTemplateAsync(NotificationKeys.ApplicationRejected);
        var stageKey = NotificationKeys.RejectionFor($"stage{Guid.NewGuid():N}"[..12]);
        var id = await QueueAsync(stageKey);
        await using var db = _fixture.CreateContext();
        var mailer = new FakeMailer();

        await Outbox(db, mailer, new FakeSettings()).DispatchAsync(CancellationToken.None);

        Assert.Contains(mailer.Sent, mail => mail.Subject.Contains("{puesto}", StringComparison.Ordinal));
        var row = await ReadAsync(id);
        Assert.Equal(NotificationStatus.Sent, row.Status);
    }

    [Fact]
    public async Task The_worker_resolves_the_tenant_in_its_own_transaction_before_a_pass()
    {
        await using var db = _fixture.CreateContext();

        // The loop in src/Cantera.Worker: the slug lookup needs a transaction, and that
        // transaction must close before the outbox opens one per row.
        Guid tenantId;

        await using (var binding = await db.Database.BeginTransactionAsync())
        {
            tenantId = await db.BindTenantBySlugAsync("acme", CancellationToken.None);
            await binding.CommitAsync();
        }

        var tenant = new CurrentTenant();
        tenant.Bind(tenantId);

        var processed = await new EfNotificationOutbox(
            db,
            tenant,
            new EfNotificationTemplateDirectory(db, tenant),
            new FakeSettings(),
            new FakeMailer(),
            new FakeValues(),
            _fixture.Clock).DispatchAsync(CancellationToken.None);

        Assert.True(processed >= 0);
    }

    private async Task EnsureTemplateAsync(string key)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        if (!await db.NotificationTemplates.AnyAsync(template => template.Key == key))
        {
            db.NotificationTemplates.Add(new NotificationTemplate
            {
                TenantId = _fixture.Acme.Id,
                Key = key,
                Locale = "es-MX",
                Subject = "Tu postulación a {puesto}",
                Body = "Cuerpo para {puesto}.",
            });

            await db.SaveChangesAsync();
        }

        await transaction.CommitAsync();
    }

    private EfNotificationOutbox Outbox(
        CanteraDbContext db, ISmtpMailer mailer, ITenantSettings settings)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new EfNotificationOutbox(
            db,
            tenant,
            new EfNotificationTemplateDirectory(db, tenant),
            settings,
            mailer,
            new FakeValues(),
            _fixture.Clock);
    }

    private async Task<string> TemplateAsync(string key)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.NotificationTemplates.Add(new NotificationTemplate
        {
            TenantId = _fixture.Acme.Id,
            Key = key,
            Locale = "es-MX",
            Subject = "Hola {candidato}",
            Body = "Cuerpo para {candidato}.",
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return key;
    }

    private async Task<Guid> QueueAsync(string key, NotificationStatus status = NotificationStatus.Pending)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var row = new NotificationLog
        {
            TenantId = _fixture.Acme.Id,
            TemplateKey = key,
            Recipient = "outbox@example.test",
            Status = status,
        };

        db.NotificationLog.Add(row);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return row.Id;
    }

    private async Task<NotificationLog> ReadAsync(Guid id)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);
        var row = await db.NotificationLog.AsNoTracking().SingleAsync(candidate => candidate.Id == id);
        await transaction.CommitAsync();
        return row;
    }

    private sealed class FakeSettings : ITenantSettings
    {
        public Task<SettingsView> ReadAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SettingsView> UpdateAsync(SettingsUpdate update, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SmtpConfiguration?> ReadSmtpAsync(CancellationToken cancellationToken) =>
            Task.FromResult<SmtpConfiguration?>(new SmtpConfiguration(
                "127.0.0.1", 25, null, null, "cantera@example.test", null, null));

        public Task<OidcConfiguration?> ReadOidcAsync(CancellationToken cancellationToken) =>
            Task.FromResult<OidcConfiguration?>(null);
    }

    private sealed class FakeValues : INotificationValues
    {
        public Task<IReadOnlyDictionary<string, string>> ResolveAsync(
            NotificationLog row, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(
                new Dictionary<string, string>(StringComparer.Ordinal) { ["candidato"] = "Lucía" });
    }

    private sealed class FakeMailer : ISmtpMailer
    {
        public bool Fail { get; init; }

        public List<(string Recipient, string Subject, string Body)> Sent { get; } = [];

        public Task<SmtpTestResult> SendTestAsync(
            SmtpConfiguration configuration, string recipient, CancellationToken cancellationToken) =>
            Task.FromResult(new SmtpTestResult(true, null, null));

        public Task SendAsync(
            SmtpConfiguration configuration,
            string recipient,
            string subject,
            string body,
            CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new InvalidOperationException("SMTP refused the message.");
            }

            Sent.Add((recipient, subject, body));
            return Task.CompletedTask;
        }
    }
}
