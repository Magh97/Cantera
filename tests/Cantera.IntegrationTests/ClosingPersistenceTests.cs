using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Contracts;
using Cantera.Domain.Offers;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-086. One offer per application, a contract whose start cannot precede its signature, and a
/// hiring document versioned per type: the three rules that make the closing auditable.
/// </summary>
public sealed class ClosingPersistenceTests : IClassFixture<PostgresFixture>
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

    public ClosingPersistenceTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task An_application_has_one_offer()
    {
        var seed = await SeedAsync("offer");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.Offers.Add(OfferFor(seed));
        await db.SaveChangesAsync();

        db.Offers.Add(OfferFor(seed));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    [Fact]
    public async Task A_contract_cannot_start_before_it_is_signed()
    {
        var seed = await SeedAsync("contract");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.Contracts.Add(new Contract
        {
            TenantId = _fixture.Acme.Id,
            ApplicationId = seed.ApplicationId,
            FileId = seed.FileId,
            ContentHash = seed.Hash,
            SignatureDate = new DateOnly(2026, 12, 10),
            StartDate = new DateOnly(2026, 12, 9),
            SignerName = "Persona Firmante",
            ContractType = ContractType.Permanent,
            RegisteredBy = seed.ActorId,
        });

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal("contract_dates_check", ((PostgresException)failure.InnerException!).ConstraintName);
    }

    [Fact]
    public async Task A_hiring_document_is_versioned_per_type()
    {
        var seed = await SeedAsync("document");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.HiringDocuments.Add(DocumentFor(seed, 1));
        await db.SaveChangesAsync();

        db.HiringDocuments.Add(DocumentFor(seed, 2));
        await db.SaveChangesAsync();

        db.HiringDocuments.Add(DocumentFor(seed, 1));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    private Offer OfferFor(Seed seed) => new()
    {
        TenantId = _fixture.Acme.Id,
        ApplicationId = seed.ApplicationId,
        SalaryMonthly = 45_000m,
        StartDate = new DateOnly(2027, 1, 15),
        ContractType = ContractType.Permanent,
        CreatedBy = seed.ActorId,
    };

    private HiringDocument DocumentFor(Seed seed, short version) => new()
    {
        TenantId = _fixture.Acme.Id,
        ApplicationId = seed.ApplicationId,
        DocumentTypeId = seed.DocumentTypeId,
        FileId = seed.FileId,
        Version = version,
        UploadedBy = seed.ActorId,
    };

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var documentType = await db.DocumentTypes.OrderBy(row => row.Key).FirstAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var hash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var file = new StoredFile
        {
            TenantId = _fixture.Acme.Id,
            StorageKey = $"acme/closing/{hash}",
            Sha256 = hash,
            SizeBytes = 2048,
            Mime = "application/pdf",
            OriginalName = "contrato.pdf",
            UploadedBy = actor.Id,
        };
        db.StoredFiles.Add(file);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"CL-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"CL-{prefix}-P-{Guid.NewGuid():N}"[..20],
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
            RequesterId = actor.Id,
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

        var candidate = new Candidate { TenantId = _fixture.Acme.Id, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register("Persona Contratada", $"closing-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(candidate);

        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = _fixture.Acme.Id,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = stage.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(application.Id, actor.Id, documentType.Id, file.Id, hash);
    }

    private sealed record Seed(Guid ApplicationId, Guid ActorId, Guid DocumentTypeId, Guid FileId, string Hash);
}
