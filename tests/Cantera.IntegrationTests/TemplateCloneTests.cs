using Cantera.Domain.Catalogs;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Catalogs;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-118 and TPL-12. The clone is an independent copy at version 1 with the responsibilities, the
/// skills and the documents of the source, and no vacancy cites it yet.
/// </summary>
public sealed class TemplateCloneTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public TemplateCloneTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Cloning_copies_the_parts_and_documents_and_starts_at_version_one()
    {
        var (sourceId, actorId) = await SeedAsync();
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);

        await using var db = _fixture.CreateContext();
        var clone = await new EfTemplateDirectory(db, tenant).CloneAsync(sourceId, actorId, CancellationToken.None);

        Assert.NotEqual(sourceId, clone.Id);
        Assert.Equal(1, clone.Version);
        Assert.EndsWith("(copia)", clone.Name, StringComparison.Ordinal);
        Assert.Equal(["Atender la operación"], clone.Responsibilities);
        Assert.Single(clone.Skills);
        Assert.Equal(1, clone.DocumentCount);
        Assert.Single(clone.Documents);

        await using var read = _fixture.CreateContext();
        await using var transaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        Assert.Equal(0, await read.Vacancies.CountAsync(vacancy => vacancy.TemplateId == clone.Id));

        var source = await read.JobTemplates.AsNoTracking()
            .Include(template => template.Responsibilities)
            .SingleAsync(template => template.Id == sourceId);

        Assert.True(source.Active);
        Assert.Single(source.Responsibilities);

        await transaction.CommitAsync();
    }

    private async Task<(Guid SourceId, Guid ActorId)> SeedAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var tenantId = _fixture.Acme.Id;
        var actor = await db.UserAccounts.FirstAsync();
        var documentType = await db.DocumentTypes.OrderBy(row => row.Key).FirstAsync();
        var suffix = $"clone-{Guid.NewGuid():N}"[..14];

        var unit = new OrgUnit { TenantId = tenantId, Code = suffix.ToUpperInvariant(), Name = $"Unidad {suffix}" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = tenantId,
            UnitId = unit.Id,
            Code = suffix.ToUpperInvariant(),
            Title = $"Puesto {suffix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = tenantId,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Plantilla {suffix}",
            Purpose = "Sostener el servicio",
            Description = "Responsable de una parte concreta del servicio.",
            SalaryMin = 30000m,
            SalaryMax = 45000m,
            Version = 1,
            Active = true,
            CreatedBy = actor.Id,
            UpdatedBy = actor.Id,
        };

        template.Responsibilities.Add(new JobTemplateResponsibility
        {
            TenantId = tenantId,
            Position = 1,
            Text = "Atender la operación",
        });

        template.Skills.Add(new JobTemplateSkill
        {
            TenantId = tenantId,
            Name = "Inglés",
            Required = false,
        });

        db.JobTemplates.Add(template);
        await db.SaveChangesAsync();

        db.JobTemplateDocuments.Add(new JobTemplateDocument
        {
            TenantId = tenantId,
            TemplateId = template.Id,
            DocumentTypeId = documentType.Id,
            Required = true,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (template.Id, actor.Id);
    }
}
