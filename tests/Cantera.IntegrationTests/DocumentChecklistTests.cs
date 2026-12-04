using Cantera.Application.Contracts;
using Cantera.Application.Abstractions;
using Cantera.Domain.Common;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Contracts;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Contracts;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-092 and CTR-01. The checklist is the template's document set: a required type without a file
/// makes the application incomplete and appears in the missing list; an optional one does not.
/// </summary>
public sealed class DocumentChecklistTests : IClassFixture<PostgresFixture>, IDisposable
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
        ["Identificación oficial", "Carta de recomendación"],
        "Puesto de prueba",
        "Unidad de prueba");

    private readonly PostgresFixture _fixture;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"cantera-hiring-{Guid.NewGuid():N}");

    public DocumentChecklistTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_required_type_without_a_file_makes_the_checklist_incomplete()
    {
        var seed = await SeedAsync("checklist");

        await using var db = _fixture.CreateContext();
        var checklist = await Checklist(db).ReadAsync(seed.ApplicationId, CancellationToken.None);

        Assert.False(checklist.Complete);
        Assert.Equal(2, checklist.Items.Count);
        Assert.True(checklist.Items[0].Required);
        Assert.Contains(seed.RequiredName, checklist.MissingRequired);
        Assert.Null(checklist.Items[0].FileId);
        Assert.False(checklist.Items[1].Required);
    }

    [Fact]
    public async Task The_latest_version_is_the_one_the_checklist_shows()
    {
        var seed = await SeedAsync("versions");

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

            db.HiringDocuments.Add(new HiringDocument
            {
                TenantId = _fixture.Acme.Id,
                ApplicationId = seed.ApplicationId,
                DocumentTypeId = seed.RequiredTypeId,
                FileId = seed.FirstFileId,
                Version = 1,
                UploadedBy = seed.ActorId,
            });

            db.HiringDocuments.Add(new HiringDocument
            {
                TenantId = _fixture.Acme.Id,
                ApplicationId = seed.ApplicationId,
                DocumentTypeId = seed.RequiredTypeId,
                FileId = seed.SecondFileId,
                Version = 2,
                UploadedBy = seed.ActorId,
            });

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            var checklist = await Checklist(db).ReadAsync(seed.ApplicationId, CancellationToken.None);
            var required = Assert.Single(checklist.Items, item => item.DocumentTypeId == seed.RequiredTypeId);

            Assert.True(checklist.Complete);
            Assert.True(required.Present);
            Assert.Equal(2, (int)required.Version!.Value);
            Assert.Equal("identificacion-v2.pdf", required.FileName);
            Assert.Empty(checklist.MissingRequired);
        }
    }

    [Fact]
    public async Task Uploading_the_same_type_twice_creates_two_versions()
    {
        var seed = await SeedAsync("upload");
        await using var db = _fixture.CreateContext();
        var handler = UploadHandler(db, seed.ActorId);

        var first = await handler.HandleAsync(
            seed.ApplicationId,
            seed.RequiredTypeId,
            new MemoryStream(Pdf(Guid.NewGuid().ToString("N"))),
            "identificacion.pdf",
            "application/pdf",
            CancellationToken.None);

        Assert.Equal(1, (int)first.Version);

        var second = await handler.HandleAsync(
            seed.ApplicationId,
            seed.RequiredTypeId,
            new MemoryStream(Pdf(Guid.NewGuid().ToString("N"))),
            "identificacion-corregida.pdf",
            "application/pdf",
            CancellationToken.None);

        Assert.Equal(2, (int)second.Version);

        var checklist = await Checklist(db).ReadAsync(seed.ApplicationId, CancellationToken.None);
        var required = Assert.Single(checklist.Items, item => item.DocumentTypeId == seed.RequiredTypeId);

        Assert.True(checklist.Complete);
        Assert.Equal(2, (int)required.Version!.Value);
        Assert.Equal("identificacion-corregida.pdf", required.FileName);
    }

    [Fact]
    public async Task An_executable_is_refused_before_a_document_exists()
    {
        var seed = await SeedAsync("executable");
        await using var db = _fixture.CreateContext();

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            UploadHandler(db, seed.ActorId).HandleAsync(
                seed.ApplicationId,
                seed.RequiredTypeId,
                new MemoryStream([(byte)'M', (byte)'Z', 0x00, 0x00]),
                "identificacion.pdf",
                "application/pdf",
                CancellationToken.None));

        Assert.Equal(ErrorCodes.FileRejected, refusal.Code);

        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);
        Assert.Equal(0, await db.HiringDocuments.CountAsync(row => row.ApplicationId == seed.ApplicationId));
    }

    [Fact]
    public async Task A_type_the_template_does_not_ask_for_is_refused()
    {
        var seed = await SeedAsync("unexpected");
        await using var db = _fixture.CreateContext();

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            UploadHandler(db, seed.ActorId).HandleAsync(
                seed.ApplicationId,
                seed.UnexpectedTypeId,
                new MemoryStream(Pdf(Guid.NewGuid().ToString("N"))),
                "otro.pdf",
                "application/pdf",
                CancellationToken.None));

        Assert.Equal(ErrorCodes.ValidationFailed, refusal.Code);
        Assert.Equal("documentTypeId", refusal.Field);
    }

    private static byte[] Pdf(string marker) =>
        System.Text.Encoding.ASCII.GetBytes($"%PDF-1.7 contenido de prueba {marker}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => null;

        public string CorrelationId => "test";

        public string? IpAddress => null;
    }

    private EfDocumentChecklistDirectory Checklist(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new EfDocumentChecklistDirectory(db, tenant);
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

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var documentTypes = await db.DocumentTypes.OrderBy(row => row.Key).Take(3).ToListAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var firstFile = File(db, actor.Id, "identificacion-v1.pdf");
        var secondFile = File(db, actor.Id, "identificacion-v2.pdf");
        await db.SaveChangesAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Acme.Id,
            Code = $"DC-{prefix}-{Guid.NewGuid():N}"[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unit.Id,
            Code = $"DC-{prefix}-P-{Guid.NewGuid():N}"[..20],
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

        db.JobTemplateDocuments.AddRange(
            new JobTemplateDocument
            {
                TenantId = _fixture.Acme.Id,
                TemplateId = template.Id,
                DocumentTypeId = documentTypes[0].Id,
                Required = true,
            },
            new JobTemplateDocument
            {
                TenantId = _fixture.Acme.Id,
                TemplateId = template.Id,
                DocumentTypeId = documentTypes[1].Id,
                Required = false,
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
        candidate.Register("Persona Documentada", $"documents-{Guid.NewGuid():N}@example.test", phone: null);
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

        return new Seed(
            application.Id,
            actor.Id,
            documentTypes[0].Id,
            documentTypes[0].Name,
            documentTypes[2].Id,
            firstFile.Id,
            secondFile.Id);
    }

    private StoredFile File(CanteraDbContext db, Guid actorId, string name)
    {
        var hash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var file = new StoredFile
        {
            TenantId = _fixture.Acme.Id,
            StorageKey = $"acme/docs/{hash}",
            Sha256 = hash,
            SizeBytes = 1024,
            Mime = "application/pdf",
            OriginalName = name,
            UploadedBy = actorId,
        };

        db.StoredFiles.Add(file);
        return file;
    }

    private sealed record Seed(
        Guid ApplicationId,
        Guid ActorId,
        Guid RequiredTypeId,
        string RequiredName,
        Guid UnexpectedTypeId,
        Guid FirstFileId,
        Guid SecondFileId);
}
