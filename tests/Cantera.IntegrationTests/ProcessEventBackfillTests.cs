using Cantera.Domain.Candidates;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-097. The backfill reads the stage transition and the finalist and writes the events they never
/// had; a second run adds nothing.
/// </summary>
public sealed class ProcessEventBackfillTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public ProcessEventBackfillTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_backfill_reconstructs_once_and_never_duplicates()
    {
        var (applicationId, finalistId) = await SeedAsync();

        await using var db = _fixture.CreateContext();
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Login.Id);
        var backfill = new EfProcessEventBackfill(db, tenant);

        var first = await backfill.RunAsync(CancellationToken.None);
        Assert.True(first >= 2);

        var secondDb = _fixture.CreateContext();
        var second = new EfProcessEventBackfill(secondDb, tenant);
        var again = await second.RunAsync(CancellationToken.None);
        Assert.Equal(0, again);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Login.Id);

        Assert.Equal(1, await read.ProcessEvents.AsNoTracking()
            .CountAsync(row => row.Entity == "application"
                && row.EntityId == applicationId
                && row.Action == "stage.moved"));
        Assert.Equal(1, await read.ProcessEvents.AsNoTracking()
            .CountAsync(row => row.Entity == "finalist"
                && row.EntityId == finalistId
                && row.Action == "finalist.proposed"));

        await transaction.CommitAsync();
    }

    private async Task<(Guid ApplicationId, Guid FinalistId)> SeedAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var stages = await db.PipelineStages.OrderBy(row => row.Position).ToListAsync();
        var received = stages.Single(row => row.Key == "received");
        var screening = stages.Single(row => row.Key == "screening");
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var admin = await db.UserAccounts.SingleAsync(row => row.Email == PostgresFixture.LoginEmail);
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var unit = new OrgUnit { TenantId = _fixture.Login.Id, Code = $"BF-{suffix}", Name = $"Unidad {suffix}" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"BF-{suffix}-P",
            Title = $"Puesto {suffix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new Domain.Catalogs.JobTemplate
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Plantilla {suffix}",
            Purpose = "Sostener el servicio",
            Description = "Responsable de una parte concreta del servicio.",
            SalaryMin = 30000m,
            SalaryMax = 45000m,
            Version = 1,
        };
        db.JobTemplates.Add(template);
        await db.SaveChangesAsync();

        var request = new HeadcountRequest
        {
            TenantId = _fixture.Login.Id,
            Kind = RequestKind.New,
            UnitId = unit.Id,
            TemplateId = template.Id,
            PositionId = position.Id,
            Headcount = 1,
            Justification = "La plaza quedó vacante y sostiene una parte concreta del servicio.",
            BudgetMonthly = 38000m,
            FundingSource = "Presupuesto de operación",
            RequesterId = admin.Id,
        };
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();

        var vacancy = new Vacancy
        {
            TenantId = _fixture.Login.Id,
            RequestId = request.Id,
            TemplateId = template.Id,
            TemplateVersion = template.Version,
            TemplateSnapshot = VacancySnapshot.Empty,
            UnitId = unit.Id,
            PositionId = position.Id,
            Openings = 1,
        };
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync();

        var candidate = new Candidate { TenantId = _fixture.Login.Id, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register($"Backfill {suffix}", $"backfill-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = _fixture.Login.Id,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = screening.Id,
            PreviousStageId = received.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();

        db.StageTransitions.Add(new StageTransition
        {
            TenantId = _fixture.Login.Id,
            ApplicationId = application.Id,
            FromStageId = received.Id,
            ToStageId = screening.Id,
            ActorId = admin.Id,
            OccurredAt = _fixture.Clock.UtcNow.AddDays(-1),
        });

        var finalist = new Finalist
        {
            TenantId = _fixture.Login.Id,
            ApplicationId = application.Id,
            ProposedBy = admin.Id,
            ProposedAt = _fixture.Clock.UtcNow.AddDays(-1),
            CreatedAt = _fixture.Clock.UtcNow.AddDays(-1),
            UpdatedAt = _fixture.Clock.UtcNow.AddDays(-1),
        };
        db.Finalists.Add(finalist);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (application.Id, finalist.Id);
    }
}
