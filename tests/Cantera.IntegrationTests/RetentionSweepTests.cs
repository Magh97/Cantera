using Cantera.Application.Abstractions;
using Cantera.Domain.Candidates;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Candidates;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-114 and CAN-06. The sweep uses the candidate's last activity and the tenant's retention: the
/// old record is anonymized, the current one is untouched, and the count is the processed rows.
/// </summary>
public sealed class RetentionSweepTests : IClassFixture<PostgresFixture>, IDisposable
{
    private readonly PostgresFixture _fixture;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"cantera-sweep-{Guid.NewGuid():N}");

    public RetentionSweepTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_sweep_anonymizes_only_the_candidate_past_retention()
    {
        await using var db = _fixture.CreateContext();
        var old = await CandidateAsync(db, _fixture.Clock.UtcNow.AddMonths(-30));
        var current = await CandidateAsync(db, _fixture.Clock.UtcNow);

        Guid actorId;
        await using (var actorTransaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id))
        {
            actorId = await db.UserAccounts.Select(row => row.Id).FirstAsync();
            await actorTransaction.CommitAsync();
        }

        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        var storage = new LocalFileStorage(_root);
        var eraser = new EfCandidateEraser(
            db,
            tenant,
            storage,
            new EfAuditWriter(db, new Actor(actorId), tenant),
            _fixture.Clock);

        var job = new EfRetentionSweepJob(db, tenant, eraser, _fixture.Clock);
        var processed = await job.RunAsync(CancellationToken.None);

        Assert.Equal(1, processed);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var oldRow = await read.Candidates.AsNoTracking().SingleAsync(row => row.Id == old);
        var currentRow = await read.Candidates.AsNoTracking().SingleAsync(row => row.Id == current);

        Assert.NotNull(oldRow.AnonymizedAt);
        Assert.Null(currentRow.AnonymizedAt);

        await transaction.CommitAsync();
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private async Task<Guid> CandidateAsync(CanteraDbContext db, DateTimeOffset lastActivity)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Acme.Id,
            LastActivityAt = lastActivity,
        };

        candidate.Register("Persona de retención", $"retention-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return candidate.Id;
    }

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => null;

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
