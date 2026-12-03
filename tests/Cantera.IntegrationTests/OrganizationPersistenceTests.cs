using Cantera.Domain.Org;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-011. The three tables of the organization, with the constraints that make the tree a
/// tree: a unit nests three levels, a position declares the line, and an employee with a
/// manager reads back complete with every field the roster promises.
/// </summary>
public sealed class OrganizationPersistenceTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public OrganizationPersistenceTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_unit_tree_three_levels_deep_reads_back_with_its_parent()
    {
        var (root, child, leaf) = await SeedUnitTreeAsync("tri");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var units = await db.OrgUnits.AsNoTracking().ToListAsync();

        Assert.Equal(3, units.Count(unit => unit.Code.StartsWith("TRI", StringComparison.Ordinal)));
        Assert.Equal(root.Id, units.Single(unit => unit.Id == child.Id).ParentId);
        Assert.Equal(child.Id, units.Single(unit => unit.Id == leaf.Id).ParentId);
    }

    [Fact]
    public async Task An_employee_with_a_manager_reads_back_complete()
    {
        var (root, _, leaf) = await SeedUnitTreeAsync("emp");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var directorPosition = new Position { TenantId = _fixture.Acme.Id, UnitId = root.Id, Code = "EMP-DIR", Title = "Dirección" };
        var analystPosition = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = leaf.Id,
            Code = "EMP-ANA",
            Title = "Analista",
            ParentPositionId = directorPosition.Id,
        };
        db.Positions.AddRange(directorPosition, analystPosition);
        await db.SaveChangesAsync();

        var director = new Employee
        {
            TenantId = _fixture.Acme.Id,
            EmployeeNumber = "E-001",
            FullName = "Ana Ruiz",
            WorkEmail = "ana.ruiz@acme.test",
            PositionId = directorPosition.Id,
            UnitId = root.Id,
            HireDate = new DateOnly(2021, 3, 1),
        };
        var analyst = new Employee
        {
            TenantId = _fixture.Acme.Id,
            EmployeeNumber = "E-002",
            FullName = "Beto Lara",
            PositionId = analystPosition.Id,
            UnitId = leaf.Id,
            ManagerId = director.Id,
            HireDate = new DateOnly(2024, 7, 15),
        };
        db.Employees.AddRange(director, analyst);
        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        await using var read = _fixture.CreateContext();
        await using var readTransaction = await read.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var loaded = await read.Employees
            .AsNoTracking()
            .SingleAsync(employee => employee.EmployeeNumber == "E-002");

        Assert.Equal("Beto Lara", loaded.FullName);
        Assert.Equal(new DateOnly(2024, 7, 15), loaded.HireDate);
        Assert.Equal(EmployeeStatus.Active, loaded.Status);
        Assert.Equal(analystPosition.Id, loaded.PositionId);
        Assert.Equal(leaf.Id, loaded.UnitId);
        Assert.Equal(director.Id, loaded.ManagerId);
        Assert.Null(loaded.TerminationDate);

        await readTransaction.CommitAsync();
    }

    [Fact]
    public async Task A_terminated_employee_without_a_date_is_refused_by_the_database()
    {
        var (root, _, _) = await SeedUnitTreeAsync("term");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        var position = new Position { TenantId = _fixture.Acme.Id, UnitId = root.Id, Code = "TERM-POS", Title = "Puesto" };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        db.Employees.Add(new Employee
        {
            TenantId = _fixture.Acme.Id,
            EmployeeNumber = "E-TERM",
            FullName = "Sin fecha",
            PositionId = position.Id,
            UnitId = root.Id,
            HireDate = new DateOnly(2024, 1, 1),
            Status = EmployeeStatus.Terminated,
        });

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.IsType<PostgresException>(failure.InnerException);
        Assert.Contains("employee_termination_coherent", failure.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_employees_cannot_share_the_number()
    {
        var (root, _, _) = await SeedUnitTreeAsync("dup");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        // Two chairs, so the only rule under test is the number: a single-headcount chair would
        // refuse the second person first, and the test would pass for the wrong reason.
        var position = new Position
        {
            TenantId = _fixture.Acme.Id,
            UnitId = root.Id,
            Code = "DUP-POS",
            Title = "Puesto",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        db.Employees.Add(new Employee
        {
            TenantId = _fixture.Acme.Id,
            EmployeeNumber = "E-DUP",
            FullName = "Primero",
            PositionId = position.Id,
            UnitId = root.Id,
            HireDate = new DateOnly(2024, 1, 1),
        });
        await db.SaveChangesAsync();

        db.Employees.Add(new Employee
        {
            TenantId = _fixture.Acme.Id,
            EmployeeNumber = "E-DUP",
            FullName = "Segundo",
            PositionId = position.Id,
            UnitId = root.Id,
            HireDate = new DateOnly(2024, 2, 1),
        });

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.IsType<PostgresException>(failure.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)failure.InnerException!).SqlState);
    }

    private async Task<(OrgUnit Root, OrgUnit Child, OrgUnit Leaf)> SeedUnitTreeAsync(string prefix)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var root = new OrgUnit { TenantId = _fixture.Acme.Id, Code = $"{prefix.ToUpperInvariant()}-1-{suffix}", Name = "Dirección" };
        var child = new OrgUnit { TenantId = _fixture.Acme.Id, Code = $"{prefix.ToUpperInvariant()}-2-{suffix}", Name = "Operaciones", ParentId = root.Id };
        var leaf = new OrgUnit { TenantId = _fixture.Acme.Id, Code = $"{prefix.ToUpperInvariant()}-3-{suffix}", Name = "Almacén", ParentId = child.Id };

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);

        db.OrgUnits.AddRange(root, child, leaf);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return (root, child, leaf);
    }
}
