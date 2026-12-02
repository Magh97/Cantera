using Cantera.Domain.Catalogs;
using Cantera.Domain.Org;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-017. The criterion is the band: a template whose maximum is below its minimum cannot be
/// inserted, and the refusal comes from the table, not from a validator someone can skip.
/// The rest of the file proves the parts of a template travel with it.
/// </summary>
public sealed class JobTemplatePersistenceTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public JobTemplatePersistenceTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_maximum_below_the_minimum_is_refused_by_the_table()
    {
        var (unitId, positionId) = await SeedUnitAndPositionAsync("BAND");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.JobTemplates.Add(new JobTemplate
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unitId,
            PositionId = positionId,
            Name = "Banda invertida",
            Purpose = "Probar la banda",
            Description = "No debería insertarse",
            SalaryMin = 50_000m,
            SalaryMax = 40_000m,
        });

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.IsType<PostgresException>(failure.InnerException);
        Assert.Contains("job_template_salary_band", failure.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_template_reads_back_with_its_ordered_responsibilities_and_its_skills()
    {
        var (unitId, positionId) = await SeedUnitAndPositionAsync("FULL");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var template = new JobTemplate
        {
            TenantId = _fixture.Acme.Id,
            UnitId = unitId,
            PositionId = positionId,
            Name = "Analista de almacén",
            Purpose = "Mantener el inventario al día",
            Description = "Recibe, registra y despacha mercancía.",
            SalaryMin = 18_000m,
            SalaryMax = 24_500m,
        };

        template.Responsibilities.Add(new JobTemplateResponsibility { TenantId = _fixture.Acme.Id, Position = 2, Text = "Registrar entradas" });
        template.Responsibilities.Add(new JobTemplateResponsibility { TenantId = _fixture.Acme.Id, Position = 1, Text = "Verificar existencias" });
        template.Skills.Add(new JobTemplateSkill { TenantId = _fixture.Acme.Id, Name = "Excel", Required = true });
        template.Skills.Add(new JobTemplateSkill { TenantId = _fixture.Acme.Id, Name = "Montacargas", Required = false });

        db.JobTemplates.Add(template);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var loaded = await read.JobTemplates
            .AsNoTracking()
            .Include(candidate => candidate.Responsibilities)
            .Include(candidate => candidate.Skills)
            .SingleAsync(candidate => candidate.Id == template.Id);

        Assert.Equal(1, loaded.Version);
        Assert.Equal(18_000m, loaded.SalaryMin);
        Assert.Equal(24_500m, loaded.SalaryMax);

        var ordered = loaded.Responsibilities.OrderBy(responsibility => responsibility.Position).Select(responsibility => responsibility.Text).ToList();
        Assert.Equal(["Verificar existencias", "Registrar entradas"], ordered);
        Assert.Contains(loaded.Skills, skill => skill.Name == "Montacargas" && !skill.Required);

        await readTransaction.CommitAsync();
    }

    [Fact]
    public async Task Two_versions_of_the_same_name_coexist_and_a_repeated_one_does_not()
    {
        var (unitId, positionId) = await SeedUnitAndPositionAsync("VER");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.JobTemplates.Add(Template(unitId, positionId, "Supervisor", version: 1));
        db.JobTemplates.Add(Template(unitId, positionId, "Supervisor", version: 2));
        await db.SaveChangesAsync();

        db.JobTemplates.Add(Template(unitId, positionId, "Supervisor", version: 2));

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.IsType<PostgresException>(failure.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    private JobTemplate Template(Guid unitId, Guid positionId, string name, int version) => new()
    {
        TenantId = _fixture.Acme.Id,
        UnitId = unitId,
        PositionId = positionId,
        Name = name,
        Purpose = "Propósito",
        Description = "Descripción",
        SalaryMin = 10_000m,
        SalaryMax = 20_000m,
        Version = version,
    };

    private async Task<(Guid UnitId, Guid PositionId)> SeedUnitAndPositionAsync(string prefix)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var unit = new OrgUnit { TenantId = _fixture.Acme.Id, Code = $"{prefix}-U-{suffix}", Name = "Unidad" };
        var position = new Position { TenantId = _fixture.Acme.Id, UnitId = unit.Id, Code = $"{prefix}-P-{suffix}", Title = "Puesto" };

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.OrgUnits.Add(unit);
        db.Positions.Add(position);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (unit.Id, position.Id);
    }
}
