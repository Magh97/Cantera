using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Candidates;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-017. The checklist takes its required types from the template of the latest active application
/// and falls back to the builtin types except `otro` when there is none. One current document per
/// type; a required type without an approved row keeps the checklist incomplete.
/// </summary>
public sealed class CandidateDocumentTests : IClassFixture<PostgresFixture>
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

    public CandidateDocumentTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Without_an_application_the_builtin_types_except_otro_are_required()
    {
        var candidateId = await CandidateAsync();

        await using var db = _fixture.CreateContext();
        var directory = Directory(db);
        var checklist = await directory.ChecklistAsync(candidateId, CancellationToken.None);

        Assert.Equal(5, checklist.Required);
        Assert.False(checklist.Complete);
        Assert.Equal(5, checklist.Pending);
        Assert.DoesNotContain(checklist.Items, item => item.Key == "other");

        var type = Assert.Single(checklist.Items, item => item.Key == "identification");
        Assert.True(type.Required);
        Assert.Null(type.Status);

        await using (var write = _fixture.CreateContext())
        {
            await using var transaction = await write.BeginTenantTransactionAsync(_fixture.Login.Id);
            var file = StoredFile(write, "identificacion.pdf");
            await write.SaveChangesAsync();

            var document = CandidateDocument.Create(
                _fixture.Login.Id, candidateId, type.DocumentTypeId, file.Id, 1, _fixture.Clock.UtcNow);
            var reviewer = await write.UserAccounts.Select(user => user.Id).FirstAsync();
            document.Approve(reviewer, _fixture.Clock.UtcNow);
            write.CandidateDocuments.Add(document);
            await write.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using var read = _fixture.CreateContext();
        var after = await Directory(read).ChecklistAsync(candidateId, CancellationToken.None);
        var approved = Assert.Single(after.Items, item => item.Key == "identification");
        Assert.Equal("approved", approved.Status);
        Assert.NotNull(approved.FileId);
        Assert.Equal(1, after.Approved);
        Assert.Equal(4, after.Pending);
        Assert.False(after.Complete);
    }

    [Fact]
    public async Task The_template_of_the_latest_application_decides_the_required_types()
    {
        var seed = await TemplateSeedAsync();

        await using var db = _fixture.CreateContext();
        var checklist = await Directory(db).ChecklistAsync(seed.CandidateId, CancellationToken.None);

        Assert.Equal(1, checklist.Required);
        Assert.Equal(1, checklist.Pending);
        Assert.False(checklist.Complete);

        var required = Assert.Single(checklist.Items, item => item.Required);
        Assert.Equal(seed.RequiredTypeId, required.DocumentTypeId);
        Assert.Contains(checklist.Items, item => item.DocumentTypeId == seed.OptionalTypeId && !item.Required);

        await using (var write = _fixture.CreateContext())
        {
            await using var transaction = await write.BeginTenantTransactionAsync(_fixture.Login.Id);
            var file = StoredFile(write, "required.pdf");
            await write.SaveChangesAsync();

            var document = CandidateDocument.Create(
                _fixture.Login.Id, seed.CandidateId, seed.RequiredTypeId, file.Id, 1, _fixture.Clock.UtcNow);
            document.Approve(seed.ReviewerId, _fixture.Clock.UtcNow);
            write.CandidateDocuments.Add(document);
            await write.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using var read = _fixture.CreateContext();
        var approved = await Directory(read).ChecklistAsync(seed.CandidateId, CancellationToken.None);
        Assert.True(approved.Complete);
        Assert.Equal(1, approved.Approved);
    }

    [Fact]
    public async Task Two_current_documents_of_the_same_type_are_refused()
    {
        var candidateId = await CandidateAsync();

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var documentType = await db.DocumentTypes.OrderBy(type => type.Key).FirstAsync();
        var first = StoredFile(db, "one.pdf");
        var second = StoredFile(db, "two.pdf");
        await db.SaveChangesAsync();

        db.CandidateDocuments.Add(CandidateDocument.Create(
            _fixture.Login.Id, candidateId, documentType.Id, first.Id, 1, _fixture.Clock.UtcNow));
        await db.SaveChangesAsync();

        db.CandidateDocuments.Add(CandidateDocument.Create(
            _fixture.Login.Id, candidateId, documentType.Id, second.Id, 2, _fixture.Clock.UtcNow));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        await transaction.RollbackAsync();
    }

    private EfCandidateDocumentDirectory Directory(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Login.Id);
        var actor = new Actor(Guid.NewGuid());
        var storage = new LocalFileStorage(Path.Combine(Path.GetTempPath(), $"cantera-docs-{Guid.NewGuid():N}"));

        return new EfCandidateDocumentDirectory(
            db,
            tenant,
            storage,
            new EfAuditWriter(db, actor, tenant),
            new EfProcessEventWriter(db, actor, tenant, _fixture.Clock),
            new EfNotifier(db, tenant),
            _fixture.Clock);
    }

    private async Task<Guid> CandidateAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register($"Documentos {suffix}", $"documents-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return candidate.Id;
    }

    private async Task<Seed> TemplateSeedAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var types = await db.DocumentTypes.OrderBy(row => row.Key).Take(2).ToListAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Login.Id,
            Code = $"CD-{Guid.NewGuid():N}"[..16],
            Name = "Unidad documentos",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"CD-P-{Guid.NewGuid():N}"[..20],
            Title = "Puesto documentos",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = "Plantilla documentos",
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
                TenantId = _fixture.Login.Id,
                TemplateId = template.Id,
                DocumentTypeId = types[0].Id,
                Required = true,
            },
            new JobTemplateDocument
            {
                TenantId = _fixture.Login.Id,
                TemplateId = template.Id,
                DocumentTypeId = types[1].Id,
                Required = false,
            });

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
            RequesterId = actor.Id,
        };
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();

        var vacancy = new Vacancy
        {
            TenantId = _fixture.Login.Id,
            RequestId = request.Id,
            TemplateId = template.Id,
            TemplateVersion = template.Version,
            TemplateSnapshot = Snapshot,
            UnitId = unit.Id,
            PositionId = position.Id,
            Openings = 1,
        };
        db.Vacancies.Add(vacancy);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register("Persona Documentada", $"documents-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        db.Applications.Add(new CandidateApplication
        {
            TenantId = _fixture.Login.Id,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = stage.Id,
            SourceChannelId = channel.Id,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(candidate.Id, types[0].Id, types[1].Id, actor.Id);
    }

    private StoredFile StoredFile(CanteraDbContext db, string name)
    {
        var file = new StoredFile
        {
            TenantId = _fixture.Login.Id,
            StorageKey = $"tests/{Guid.NewGuid():N}",
            Sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            SizeBytes = 128,
            Mime = "application/pdf",
            OriginalName = name,
        };

        db.StoredFiles.Add(file);
        return file;
    }

    private sealed record Seed(Guid CandidateId, Guid RequiredTypeId, Guid OptionalTypeId, Guid ReviewerId);

    private sealed class Actor(Guid actorId) : IAuditContext
    {
        public Guid? ActorId => actorId;

        public string? ActorRole => "administrator";

        public string CorrelationId => Guid.NewGuid().ToString("D");

        public string? IpAddress => "127.0.0.1";
    }
}
