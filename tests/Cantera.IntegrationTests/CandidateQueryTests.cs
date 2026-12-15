using Cantera.Application.Candidates;
using Cantera.Application.Pipeline;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Candidates;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-057, CAN-02 and CAN-03. A search by address returns the person with the application and stage
/// that put them there; a merge moves the absorbed applications and timeline to the survivor, writes
/// the merge event, and leaves the absorbed record unreadable.
/// </summary>
public sealed class CandidateQueryTests : IClassFixture<PostgresFixture>
{
    private static readonly VacancySnapshot Snapshot = new(
        "Puesto de prueba",
        "Sostener el servicio",
        "Responsable de una parte concreta del servicio.",
        30000m,
        45000m,
        1,
        ["Una responsabilidad"],
        [new VacancySkill("Inglés", false)],
        ["Identificación oficial"],
        "Puesto de prueba",
        "Unidad de prueba");

    private readonly PostgresFixture _fixture;

    public CandidateQueryTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_search_by_email_returns_the_application_and_stage()
    {
        var seed = await SeedAsync("search", vacancies: 1);
        var email = $"busqueda-{Guid.NewGuid():N}@example.test";

        var candidateId = await CandidateAsync("Persona Buscada", email, seed.Vacancies[0], seed);

        await using var db = _fixture.CreateContext();
        var results = await Directory(db).SearchAsync(null, email, null, null, 0, 100, CancellationToken.None);

        var hit = Assert.Single(results);
        Assert.Equal(candidateId, hit.Id);
        Assert.Equal(email, hit.Email);

        var application = Assert.Single(hit.Applications);
        Assert.Equal(seed.Vacancies[0], application.VacancyId);
        Assert.Equal(seed.ReceivedStageId, application.StageId);
        Assert.Equal("Recepción", application.Stage);
        Assert.Equal("active", application.Status);
        Assert.Equal(seed.ChannelId, application.SourceChannelId);
    }

    [Fact]
    public async Task A_search_page_after_a_cursor_continues_after_the_last_row()
    {
        var seed = await SeedAsync("cursor", vacancies: 1);

        foreach (var name in new[] { "Persona Cursor A", "Persona Cursor B", "Persona Cursor C" })
        {
            await CandidateAsync(name, $"cursor-{Guid.NewGuid():N}@example.test", seed.Vacancies[0], seed);
        }

        await using var db = _fixture.CreateContext();
        var first = await Directory(db).SearchAsync(
            "Persona Cursor", null, null, null, 0, 2, CancellationToken.None);

        Assert.Equal(2, first.Count);
        Assert.Equal("Persona Cursor A", first[0].FullName);
        Assert.Equal("Persona Cursor B", first[1].FullName);

        var second = await Directory(db).SearchAsync(
            "Persona Cursor", null, null, null, 0, 2, CancellationToken.None, first[^1].Id);

        var third = Assert.Single(second);
        Assert.Equal("Persona Cursor C", third.FullName);

        var refused = await Assert.ThrowsAsync<DomainException>(() => Directory(db).SearchAsync(
            "Persona Cursor", null, null, null, 0, 2, CancellationToken.None, Guid.NewGuid()));

        Assert.Equal(ErrorCodes.ValidationFailed, refused.Code);
        Assert.Equal("cursor", refused.Field);
    }

    [Fact]
    public async Task A_merge_moves_the_applications_and_leaves_the_absorbed_unreadable()
    {
        var seed = await SeedAsync("merge", vacancies: 2);
        var firstEmail = $"superviviente-{Guid.NewGuid():N}@example.test";
        var secondEmail = $"absorbido-{Guid.NewGuid():N}@example.test";

        var survivorId = await CandidateAsync("Superviviente", firstEmail, seed.Vacancies[0], seed);
        var absorbedId = await CandidateAsync("Absorbido", secondEmail, seed.Vacancies[1], seed);

        await using var db = _fixture.CreateContext();
        var result = await Directory(db).MergeAsync(
            survivorId, absorbedId, seed.ActorId, _fixture.Clock.UtcNow, CancellationToken.None);

        Assert.Equal(1, result.ApplicationsMoved);
        Assert.Equal(0, result.ApplicationsDropped);

        await using var read = _fixture.CreateContext();

        var survivor = await Directory(read).GetAsync(survivorId, CancellationToken.None);
        Assert.NotNull(survivor);
        Assert.Equal(2, survivor.Applications.Count);

        var merged = survivor.Timeline.Single(entry => entry.Kind == "merged");
        Assert.Equal(seed.ActorName, merged.ActorName);
        Assert.Contains(absorbedId.ToString("D"), merged.Payload, StringComparison.Ordinal);

        Assert.Contains(
            survivor.Timeline,
            entry => entry.Kind == "merged" && entry.Payload.Contains(absorbedId.ToString("D"), StringComparison.Ordinal));

        var absorbed = await Directory(read).GetAsync(absorbedId, CancellationToken.None);
        Assert.Null(absorbed);

        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);
        var stored = await read.Candidates.AsNoTracking().SingleAsync(candidate => candidate.Id == absorbedId);
        Assert.NotNull(stored.AnonymizedAt);
        Assert.Equal(stored.AnonymousEmail, stored.Email);

        var applications = await read.Applications.AsNoTracking()
            .Where(application => application.CandidateId == survivorId)
            .Select(application => application.VacancyId)
            .ToListAsync();
        Assert.Contains(seed.Vacancies[0], applications);
        Assert.Contains(seed.Vacancies[1], applications);

        await transaction.CommitAsync();
    }

    private EfCandidateDirectory Directory(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new EfCandidateDirectory(db, tenant, _fixture.Clock, new AesSecretProtector(PostgresFixture.SigningKey));
    }

    private async Task<Guid> CandidateAsync(string name, string email, Guid vacancyId, Seed seed)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Acme.Id,
            SourceChannelId = seed.ChannelId,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register(name, email, phone: null);
        db.Candidates.Add(candidate);

        db.Applications.Add(new CandidateApplication
        {
            TenantId = _fixture.Acme.Id,
            VacancyId = vacancyId,
            CandidateId = candidate.Id,
            CurrentStageId = seed.ReceivedStageId,
            SourceChannelId = seed.ChannelId,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return candidate.Id;
    }

    private async Task<Seed> SeedAsync(string prefix, int vacancies)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stages = await db.PipelineStages.OrderBy(stage => stage.Position).ToListAsync();
        if (stages.Count == 0)
        {
            stages = PipelineCatalog.StagesFor(_fixture.Acme.Id).ToList();
            db.PipelineStages.AddRange(stages);
            await db.SaveChangesAsync();
        }

        var received = stages.OrderBy(stage => stage.Position).First();
        var channel = await db.PublicationChannels.OrderBy(candidate => candidate.Key).FirstAsync();
        var requester = await db.UserAccounts.FirstAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"CQ-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"CQ-{prefix}-P-{Guid.NewGuid():N}"[..20],
            Title = $"Puesto {prefix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Plantilla {prefix}",
            Purpose = "Sostener el servicio",
            Description = "Responsable de una parte concreta del servicio.",
            SalaryMin = 30000m,
            SalaryMax = 45000m,
            Version = 1,
        };
        db.JobTemplates.Add(template);
        await db.SaveChangesAsync();

        var ids = new List<Guid>();

        for (var index = 0; index < vacancies; index++)
        {
            var request = new HeadcountRequest
            {
                TenantId = _fixture.Acme.Id,
                Kind = RequestKind.New,
                UnitId = unit.Id,
                TemplateId = template.Id,
                PositionId = position.Id,
                Headcount = 1,
                Justification = "La plaza quedó vacante y sostiene una parte concreta del servicio.",
                BudgetMonthly = 38000m,
                FundingSource = "Presupuesto de operación",
                RequesterId = requester.Id,
            };
            db.HeadcountRequests.Add(request);
            await db.SaveChangesAsync();

            var vacancy = new Vacancy
            {
                TenantId = _fixture.Acme.Id,
                RequestId = request.Id,
                TemplateId = template.Id,
                TemplateVersion = template.Version,
                TemplateSnapshot = Snapshot,
                UnitId = unit.Id,
                PositionId = position.Id,
                Openings = 1,
            };
            db.Vacancies.Add(vacancy);
            await db.SaveChangesAsync();

            ids.Add(vacancy.Id);
        }

        await transaction.CommitAsync();

        return new Seed(ids, channel.Id, received.Id, requester.Id, requester.FullName);
    }

    private sealed record Seed(
        IReadOnlyList<Guid> Vacancies, Guid ChannelId, Guid ReceivedStageId, Guid ActorId, string ActorName);
}
