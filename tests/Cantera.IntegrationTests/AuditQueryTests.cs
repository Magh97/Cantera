using Cantera.Application.Abstractions;
using Cantera.Application.Audit;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-116, AUD-02 and AUD-04. The list is filtered and newest first; the detail is the only view with
/// the before and after snapshots.
/// </summary>
public sealed class AuditQueryTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public AuditQueryTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_query_filters_and_the_detail_carries_the_snapshots()
    {
        var entity = $"test.audit.{Guid.NewGuid():N}"[..24];
        var subject = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);

        await using var db = _fixture.CreateContext();

        await using (var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id))
        {
            var writer = new EfAuditWriter(db, new Actor(actorId), tenant);

            await writer.WriteAsync(
                entity, subject, "updated", new { name = "Antes" }, new { name = "Después" }, "motivo uno", CancellationToken.None);

            await writer.WriteAsync(
                entity, subject, "updated", new { name = "Después" }, new { name = "Final" }, "motivo dos", CancellationToken.None);

            await transaction.CommitAsync();
        }

        var directory = new EfAuditDirectory(db, tenant);

        var rows = await directory.QueryAsync(
            new AuditFilter(actorId, entity, subject, null, null, 200), CancellationToken.None);

        Assert.Equal(2, rows.Count);
        Assert.Equal("motivo dos", rows[0].Reason);
        Assert.Equal("motivo uno", rows[1].Reason);

        var detail = await directory.ReadAsync(rows[1].Id, CancellationToken.None);
        Assert.Contains("Antes", detail.Before, StringComparison.Ordinal);
        Assert.Contains("Después", detail.After, StringComparison.Ordinal);
        Assert.Equal("motivo uno", detail.Reason);

        var unknown = await Assert.ThrowsAsync<DomainException>(() =>
            directory.ReadAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Equal(ErrorCodes.NotFound, unknown.Code);
    }

    [Fact]
    public async Task An_end_before_the_start_is_refused()
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        await using var db = _fixture.CreateContext();

        var handlers = new AuditHandlers(new EfAuditDirectory(db, tenant));

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            handlers.QueryAsync(
                new AuditFilter(null, null, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(-1), 200),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.ValidationFailed, refusal.Code);
        Assert.Equal("from", refusal.Field);
    }

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => "recruiter";

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
