using Cantera.Application.Abstractions;
using Cantera.Application.Iam.Users;
using Cantera.Application.Interviews;
using Cantera.Application.Org;
using Cantera.Application.Org.Employees;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-056. The evaluator of a stage is the holder of the Nth position above the vacancy, and the
/// work email is the bridge to the account. A level nobody holds answers null.
/// </summary>
public sealed class InterviewEvaluatorTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public InterviewEvaluatorTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_first_level_is_the_direct_manager_and_a_missing_level_is_null()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var managerEmail = $"hierarchy-{suffix}@login.test";
        var manager = await _fixture.CreateUserAsync(managerEmail, "Cantera.2026!");
        var setup = await SeedAsync(suffix, managerEmail);

        using var provider = _fixture.BuildServices();
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantBinder>().Bind(_fixture.Login.Id);

        var resolver = new InterviewEvaluatorResolver(
            scope.ServiceProvider.GetRequiredService<IPositionDirectory>(),
            scope.ServiceProvider.GetRequiredService<IEmployeeDirectory>(),
            scope.ServiceProvider.GetRequiredService<IIdentityGateway>());

        var first = await resolver.ResolveAsync(setup.PositionId, 1, CancellationToken.None);
        Assert.NotNull(first);
        Assert.Equal(manager.Id, first.UserId);
        Assert.Equal($"Jefatura {suffix}", first.Name);
        Assert.Equal("hierarchy", first.Basis);

        var second = await resolver.ResolveAsync(setup.PositionId, 2, CancellationToken.None);
        Assert.Null(second);
    }

    private async Task<Seed> SeedAsync(string suffix, string managerEmail)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var unit = new OrgUnit
        {
            TenantId = _fixture.Login.Id,
            Code = $"HE-{suffix}",
            Name = $"Unidad {suffix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var parent = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"HE-{suffix}-DIR",
            Title = $"Jefatura {suffix}",
            SingleHeadcount = true,
        };
        db.Positions.Add(parent);
        await db.SaveChangesAsync();

        db.Employees.Add(new Employee
        {
            TenantId = _fixture.Login.Id,
            EmployeeNumber = $"HE-{suffix}-1",
            FullName = $"Jefatura {suffix}",
            WorkEmail = managerEmail,
            PositionId = parent.Id,
            UnitId = unit.Id,
            HireDate = new DateOnly(2023, 1, 15),
        });

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"HE-{suffix}-P",
            Title = $"Puesto {suffix}",
            ParentPositionId = parent.Id,
            SingleHeadcount = false,
        };
        db.Positions.Add(position);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(position.Id);
    }

    private sealed record Seed(Guid PositionId);
}
