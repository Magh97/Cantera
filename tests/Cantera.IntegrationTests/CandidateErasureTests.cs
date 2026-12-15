using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Contracts;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Candidates;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Cantera.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-113, CAN-05 and CAN-07. Erasing anonymises the person, removes the bytes of the CV and the
/// hiring document, keeps the application history and writes the audit; a blocked candidate cannot
/// be created again from a new intake.
/// </summary>
public sealed class CandidateErasureTests : IClassFixture<PostgresFixture>, IDisposable
{
    private static readonly VacancySnapshot Snapshot = new(
        "Puesto de borrado",
        "Sostener el servicio",
        "Responsable de una parte concreta del servicio.",
        30000m,
        45000m,
        1,
        ["Una responsabilidad"],
        [new VacancySkill("Inglés", false)],
        ["Identificación oficial"],
        "Puesto de borrado",
        "Unidad de borrado");

    private readonly PostgresFixture _fixture;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"cantera-erase-{Guid.NewGuid():N}");

    public CandidateErasureTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Erasing_anonymizes_deletes_the_files_and_keeps_the_history()
    {
        var storage = new LocalFileStorage(_root);
        var seed = await SeedAsync(storage, blocked: false);

        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);

        await using var db = _fixture.CreateContext();
        var eraser = new EfCandidateEraser(
            db,
            tenant,
            storage,
            new EfAuditWriter(db, new Actor(seed.ActorId), tenant),
            _fixture.Clock);

        var result = await eraser.EraseAsync(seed.CandidateId, CancellationToken.None);

        Assert.True(result.AnonymizedAt > DateTimeOffset.MinValue);
        Assert.False(File.Exists(Path.Combine(_root, seed.CvKey)));
        Assert.False(File.Exists(Path.Combine(_root, seed.DocumentKey)));

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var candidate = await read.Candidates.AsNoTracking()
            .SingleAsync(row => row.Id == seed.CandidateId);
        Assert.NotNull(candidate.AnonymizedAt);
        Assert.StartsWith("anonimizado-", candidate.Email, StringComparison.Ordinal);

        var audit = await read.AuditLog.AsNoTracking()
            .SingleAsync(row => row.Entity == "candidate" && row.EntityId == seed.CandidateId && row.Action == "erased");
        Assert.Equal("CAN-05 erasure", audit.Reason);

        var application = await read.Applications.AsNoTracking()
            .SingleAsync(row => row.CandidateId == seed.CandidateId);
        Assert.NotNull(application);

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task A_blocked_candidate_is_refused_when_a_new_intake_tries_to_create_one()
    {
        var seed = await SeedAsync(new LocalFileStorage(_root), blocked: true);

        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);

        await using var db = _fixture.CreateContext();
        var directory = new EfCandidateDirectory(db, tenant, _fixture.Clock, new AesSecretProtector(PostgresFixture.SigningKey));

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            directory.CreateAsync(
                new CreateCandidateCommand(seed.IntakeId, "Otra vez", null, null, "2026-01"),
                seed.ActorId,
                CancellationToken.None));

        Assert.Equal(ErrorCodes.CandidateBlocked, refusal.Code);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private async Task<Seed> SeedAsync(LocalFileStorage storage, bool blocked)
    {
        Directory.CreateDirectory(_root);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var tenantId = _fixture.Acme.Id;
        var actor = await db.UserAccounts.FirstAsync();
        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var documentType = await db.DocumentTypes.OrderBy(row => row.Key).FirstAsync();

        var unit = new OrgUnit { TenantId = tenantId, Code = $"ER-{Guid.NewGuid():N}"[..12], Name = "Unidad de borrado" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = tenantId,
            UnitId = unit.Id,
            Code = $"ER-{Guid.NewGuid():N}"[..16],
            Title = "Puesto de borrado",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = tenantId,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Plantilla de borrado {Guid.NewGuid():N}"[..40],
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
            TenantId = tenantId,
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
            TenantId = tenantId,
            RequestId = request.Id,
            TemplateId = template.Id,
            TemplateVersion = template.Version,
            TemplateSnapshot = Snapshot,
            UnitId = unit.Id,
            PositionId = position.Id,
            Openings = 1,
        };
        db.Vacancies.Add(vacancy);

        var cvKey = Key();
        var cvFile = new StoredFile
        {
            TenantId = tenantId,
            StorageKey = cvKey,
            Sha256 = Hash(),
            SizeBytes = 10,
            Mime = "application/pdf",
            OriginalName = "cv.pdf",
            UploadedBy = actor.Id,
        };
        var documentKey = Key();
        var documentFile = new StoredFile
        {
            TenantId = tenantId,
            StorageKey = documentKey,
            Sha256 = Hash(),
            SizeBytes = 10,
            Mime = "application/pdf",
            OriginalName = "identificacion.pdf",
            UploadedBy = actor.Id,
        };
        db.StoredFiles.AddRange(cvFile, documentFile);
        await db.SaveChangesAsync();

        Write(storage, cvKey);
        Write(storage, documentKey);

        var candidate = new Candidate { TenantId = tenantId, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register("Persona a borrar", $"erase-{Guid.NewGuid():N}@example.test", phone: null);
        candidate.Blocked = blocked;
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var intake = new Intake
        {
            TenantId = tenantId,
            MessageId = $"message-{Guid.NewGuid():N}",
            FromAddress = candidate.Email,
            ReceivedAt = _fixture.Clock.UtcNow,
            FileId = cvFile.Id,
            Status = IntakeStatus.Routed,
            VacancyId = vacancy.Id,
            SourceChannelId = channel.Id,
            CandidateId = blocked ? null : candidate.Id,
        };
        db.Intakes.Add(intake);
        await db.SaveChangesAsync();

        CandidateApplication? application = null;

        if (!blocked)
        {
            application = new CandidateApplication
            {
                TenantId = tenantId,
                VacancyId = vacancy.Id,
                CandidateId = candidate.Id,
                CurrentStageId = stage.Id,
                SourceChannelId = channel.Id,
            };
            db.Applications.Add(application);
            await db.SaveChangesAsync();

            db.HiringDocuments.Add(new HiringDocument
            {
                TenantId = tenantId,
                ApplicationId = application.Id,
                DocumentTypeId = documentType.Id,
                FileId = documentFile.Id,
                Version = 1,
                UploadedBy = actor.Id,
            });
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(candidate.Id, intake.Id, actor.Id, cvKey, documentKey);
    }

    private static void Write(LocalFileStorage storage, string key)
    {
        var path = Path.Combine(storage.Root, key.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [0x25, 0x50, 0x44, 0x46]);
    }

    private static string Key() => $"sha256/{Guid.NewGuid():N}"[..20].Replace("sha256/", "sha256/") + $"/{Hash()}";

    private static string Hash() => Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

    private sealed record Seed(
        Guid CandidateId, Guid IntakeId, Guid ActorId, string CvKey, string DocumentKey);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => null;

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }
}
