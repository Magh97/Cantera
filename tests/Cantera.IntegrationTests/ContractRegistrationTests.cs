using Cantera.Application.Abstractions;
using Cantera.Application.Contracts;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Contracts;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Contracts;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Candidates;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-094, CTR-03, CTR-04, CTR-06, CTR-07 and PIP-08. Registration is refused while a required
/// document is missing; with everything in place it stores the contract, moves the application to
/// Contratado, takes the opening and closes the vacancy and the request in one transaction.
/// </summary>
public sealed class ContractRegistrationTests : IClassFixture<PostgresFixture>, IDisposable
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

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"cantera-contract-{Guid.NewGuid():N}");

    public ContractRegistrationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_missing_required_document_blocks_registration()
    {
        var seed = await SeedAsync("missing");
        await using var db = _fixture.CreateContext();

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(db, seed.ActorId).HandleAsync(
                seed.ApplicationId,
                new MemoryStream(Pdf("contract")),
                "contrato.pdf",
                "application/pdf",
                new DateOnly(2026, 12, 20),
                "Ana Firmante",
                "permanent",
                new DateOnly(2027, 1, 5),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.HiringDocumentsMissing, refusal.Code);

        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);
        Assert.Equal(0, await db.Contracts.CountAsync(row => row.ApplicationId == seed.ApplicationId));
    }

    [Fact]
    public async Task Registering_stores_the_contract_and_closes_the_vacancy()
    {
        var seed = await SeedAsync("register");
        await using var db = _fixture.CreateContext();

        await UploadHandler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            seed.RequiredTypeId,
            new MemoryStream(Pdf("document")),
            "identificacion.pdf",
            "application/pdf",
            CancellationToken.None);

        var contract = await Handler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            new MemoryStream(Pdf("signed")),
            "contrato.pdf",
            "application/pdf",
            new DateOnly(2026, 12, 20),
            "Ana Firmante",
            "permanent",
            new DateOnly(2027, 1, 5),
            CancellationToken.None);

        Assert.Equal("permanent", contract.ContractType);
        Assert.Equal("closed_filled", contract.VacancyStatus);
        Assert.Equal(0, contract.Openings);
        Assert.Equal(1, contract.FilledCount);
        Assert.True(contract.RequestFilled);
        Assert.Equal(64, contract.ContentHash.Length);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var application = await read.Applications.AsNoTracking()
            .SingleAsync(row => row.Id == seed.ApplicationId);
        var stage = await read.PipelineStages.AsNoTracking()
            .SingleAsync(row => row.Id == application.CurrentStageId);
        Assert.Equal("hired", stage.Key);

        var vacancy = await read.Vacancies.AsNoTracking()
            .SingleAsync(row => row.Id == seed.VacancyId);
        Assert.Equal(VacancyStatus.ClosedFilled, vacancy.Status);

        var request = await read.HeadcountRequests.AsNoTracking()
            .SingleAsync(row => row.Id == seed.RequestId);
        Assert.Equal(RequestStatus.Filled, request.Status);

        var stored = await read.Contracts.AsNoTracking()
            .SingleAsync(row => row.Id == contract.Id);
        Assert.Equal(contract.ContentHash, stored.ContentHash);

        var queued = await read.NotificationLog.AsNoTracking()
            .Where(row => row.SubjectRef == contract.Id && row.TemplateKey == "contract.registered")
            .ToListAsync();
        Assert.Single(queued);

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task A_contract_cannot_start_before_it_is_signed()
    {
        var seed = await SeedAsync("dates");
        await using var db = _fixture.CreateContext();

        await UploadHandler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            seed.RequiredTypeId,
            new MemoryStream(Pdf("document-date")),
            "identificacion.pdf",
            "application/pdf",
            CancellationToken.None);

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(db, seed.ActorId).HandleAsync(
                seed.ApplicationId,
                new MemoryStream(Pdf("contract-date")),
                "contrato.pdf",
                "application/pdf",
                new DateOnly(2026, 12, 20),
                "Ana Firmante",
                "permanent",
                new DateOnly(2026, 12, 19),
                CancellationToken.None));

        Assert.Equal(ErrorCodes.ValidationFailed, refusal.Code);
        Assert.Equal("startDate", refusal.Field);
    }

    [Fact]
    public async Task Verifying_a_fresh_contract_matches_the_registered_hash()
    {
        var seed = await SeedAsync("verify");
        await using var db = _fixture.CreateContext();

        await UploadHandler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            seed.RequiredTypeId,
            new MemoryStream(Pdf("document-verify")),
            "identificacion.pdf",
            "application/pdf",
            CancellationToken.None);

        var contract = await Handler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            new MemoryStream(Pdf("signed-verify")),
            "contrato.pdf",
            "application/pdf",
            new DateOnly(2026, 12, 20),
            "Ana Firmante",
            "permanent",
            new DateOnly(2027, 1, 5),
            CancellationToken.None);

        var verification = await Verifier(db).HandleAsync(contract.Id, CancellationToken.None);

        Assert.True(verification.Matches);
        Assert.Equal(contract.ContentHash, verification.RegisteredHash);
        Assert.Equal(contract.ContentHash, verification.ComputedHash);
    }

    [Fact]
    public async Task A_changed_file_is_reported_as_tampered()
    {
        var seed = await SeedAsync("tamper");
        await using var db = _fixture.CreateContext();

        await UploadHandler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            seed.RequiredTypeId,
            new MemoryStream(Pdf("document-tamper")),
            "identificacion.pdf",
            "application/pdf",
            CancellationToken.None);

        var contract = await Handler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            new MemoryStream(Pdf("signed-tamper")),
            "contrato.pdf",
            "application/pdf",
            new DateOnly(2026, 12, 20),
            "Ana Firmante",
            "permanent",
            new DateOnly(2027, 1, 5),
            CancellationToken.None);

        var path = Path.Combine(
            _root, "sha256", contract.ContentHash[..2], contract.ContentHash);
        await File.WriteAllBytesAsync(path, Pdf("manipulado"), CancellationToken.None);

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            Verifier(db).HandleAsync(contract.Id, CancellationToken.None));

        Assert.Equal(ErrorCodes.ContractTampered, refusal.Code);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);
        var stored = await read.Contracts.AsNoTracking().SingleAsync(row => row.Id == contract.Id);
        Assert.Equal(contract.ContentHash, stored.ContentHash);
        await transaction.CommitAsync();
    }

    [Fact]
    public async Task Reading_a_registered_contract_returns_its_record()
    {
        var seed = await SeedAsync("read");
        await using var db = _fixture.CreateContext();

        await UploadHandler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            seed.RequiredTypeId,
            new MemoryStream(Pdf("document-read")),
            "identificacion.pdf",
            "application/pdf",
            CancellationToken.None);

        var contract = await Handler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            new MemoryStream(Pdf("signed-read")),
            "contrato.pdf",
            "application/pdf",
            new DateOnly(2026, 12, 20),
            "Ana Firmante",
            "permanent",
            new DateOnly(2027, 1, 5),
            CancellationToken.None);

        var read = await ReadHandler(db).HandleAsync(contract.Id, CancellationToken.None);

        Assert.Equal(contract.Id, read.Id);
        Assert.Equal(contract.ContentHash, read.ContentHash);
        Assert.Equal("permanent", read.ContractType);
        Assert.Equal("closed_filled", read.VacancyStatus);
        Assert.True(read.RequestFilled);

        var checklist = await ChecklistHandler(db).ReadAsync(seed.ApplicationId, CancellationToken.None);
        Assert.Equal(contract.Id, checklist.ContractId);
    }

    [Fact]
    public async Task Reading_an_unknown_contract_is_not_found()
    {
        await SeedAsync("unknown");
        await using var db = _fixture.CreateContext();

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            ReadHandler(db).HandleAsync(Guid.CreateVersion7(), CancellationToken.None));

        Assert.Equal(ErrorCodes.NotFound, refusal.Code);
    }

    [Fact]
    public async Task A_rejected_candidate_document_blocks_the_contract()
    {
        var seed = await SeedAsync("gate");

        await using (var setup = _fixture.CreateContext())
        {
            await UploadHandler(setup, seed.ActorId).HandleAsync(
                seed.ApplicationId,
                seed.RequiredTypeId,
                new MemoryStream(Pdf("hiring")),
                "identificacion.pdf",
                "application/pdf",
                CancellationToken.None);

            await using var transaction = await setup.BeginTenantTransactionAsync(_fixture.Acme.Id);
            var candidateId = await setup.Applications
                .Where(application => application.Id == seed.ApplicationId)
                .Select(application => application.CandidateId)
                .SingleAsync();
            var document = await setup.CandidateDocuments
                .SingleAsync(row => row.CandidateId == candidateId && row.Current);
            document.Reject(seed.ActorId, "Ilegible", _fixture.Clock.UtcNow);
            await setup.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using var db = _fixture.CreateContext();
        var refusal = await Assert.ThrowsAsync<DomainException>(() => Handler(db, seed.ActorId).HandleAsync(
            seed.ApplicationId,
            new MemoryStream(Pdf("contract")),
            "contrato.pdf",
            "application/pdf",
            new DateOnly(2026, 12, 20),
            "Ana Firmante",
            "permanent",
            new DateOnly(2027, 1, 5),
            CancellationToken.None));

        Assert.Equal(ErrorCodes.CandidateDocumentsIncomplete, refusal.Code);
        Assert.Contains("rejected", refusal.Message, StringComparison.OrdinalIgnoreCase);

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);
        var missingFor = await read.Applications.AsNoTracking()
            .Where(application => application.Id == seed.ApplicationId)
            .Select(application => application.CandidateId)
            .SingleAsync();
        Assert.True(await read.NotificationLog.AsNoTracking().AnyAsync(row =>
            row.TemplateKey == "candidate.documents.missing" && row.SubjectRef == missingFor));
        await readTransaction.CommitAsync();
    }

    private ReadContractHandler ReadHandler(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new ReadContractHandler(
            new EfContractDirectory(db, tenant, _fixture.Clock, new LocalFileStorage(_root), new EfNotifier(db, tenant)));
    }

    private EfDocumentChecklistDirectory ChecklistHandler(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new EfDocumentChecklistDirectory(db, tenant);
    }

    private VerifyContractHandler Verifier(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new VerifyContractHandler(
            new EfContractDirectory(db, tenant, _fixture.Clock, new LocalFileStorage(_root), new EfNotifier(db, tenant)));
    }

    private RegisterContractHandler Handler(CanteraDbContext db, Guid actorId)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new RegisterContractHandler(
            new EfDocumentChecklistDirectory(db, tenant),
            new EfCandidateDocumentDirectory(
                db,
                tenant,
                new LocalFileStorage(_root),
                new EfAuditWriter(db, new Actor(actorId), tenant),
                new EfProcessEventWriter(db, new Actor(actorId), tenant, _fixture.Clock),
                new EfNotifier(db, tenant),
                _fixture.Clock),
            new EfContractDirectory(db, tenant, _fixture.Clock, new LocalFileStorage(_root), new EfNotifier(db, tenant)),
            new LocalFileStorage(_root),
            new Actor(actorId));
    }

    private UploadHiringDocumentHandler UploadHandler(CanteraDbContext db, Guid actorId)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new UploadHiringDocumentHandler(
            new EfDocumentChecklistDirectory(db, tenant),
            new LocalFileStorage(_root),
            new Actor(actorId));
    }

    private static byte[] Pdf(string marker) =>
        System.Text.Encoding.ASCII.GetBytes($"%PDF-1.7 contrato {marker}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var documentType = await db.DocumentTypes.OrderBy(row => row.Key).FirstAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"CR-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"CR-{prefix}-P-{Guid.NewGuid():N}"[..20],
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

        db.JobTemplateDocuments.Add(new JobTemplateDocument
        {
            TenantId = _fixture.Acme.Id,
            TemplateId = template.Id,
            DocumentTypeId = documentType.Id,
            Required = true,
        });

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
            Status = RequestStatus.Approved,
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
        candidate.Register("Persona Contratada", $"contracted-{Guid.NewGuid():N}@example.test", phone: null);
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

        // V2-073. The contract is registered from a scheduled signing appointment.
        db.SigningAppointments.Add(new SigningAppointment
        {
            TenantId = _fixture.Acme.Id,
            ApplicationId = application.Id,
            ScheduledAt = _fixture.Clock.UtcNow.AddDays(1),
            CreatedBy = actor.Id,
            CreatedAt = _fixture.Clock.UtcNow,
            UpdatedAt = _fixture.Clock.UtcNow,
        });
        await db.SaveChangesAsync();

        // V2-020. The candidate record is complete, so the contract gate lets these tests reach the
        // hiring-document rules they were written for.
        var recordFile = new StoredFile
        {
            TenantId = _fixture.Acme.Id,
            StorageKey = $"tests/{Guid.NewGuid():N}",
            Sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            SizeBytes = 128,
            Mime = "application/pdf",
            OriginalName = "identificacion.pdf",
        };
        db.StoredFiles.Add(recordFile);
        await db.SaveChangesAsync();

        var recordDocument = CandidateDocument.Create(
            _fixture.Acme.Id, candidate.Id, documentType.Id, recordFile.Id, 1, _fixture.Clock.UtcNow);
        recordDocument.Approve(actor.Id, _fixture.Clock.UtcNow);
        db.CandidateDocuments.Add(recordDocument);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(
            application.Id,
            actor.Id,
            documentType.Id,
            vacancy.Id,
            request.Id);
    }

    private sealed record Seed(
        Guid ApplicationId, Guid ActorId, Guid RequiredTypeId, Guid VacancyId, Guid RequestId);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => null;

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
