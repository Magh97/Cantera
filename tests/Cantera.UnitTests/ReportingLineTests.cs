using Cantera.Application.Org;
using Cantera.Domain.Org;

namespace Cantera.UnitTests;

/// <summary>
/// ORG-09 as a walk, without a database: the override beats the position line, the line answers when
/// there is no override, the chain goes all the way up, and a loop in the data ends the walk instead
/// of the process.
/// </summary>
public sealed class ReportingLineTests
{
    [Fact]
    public void The_manager_override_wins_over_the_position_line()
    {
        var tree = Tree();
        var boss = Person("BOSS", tree.Root.Id);
        var other = Person("OTHER", tree.Root.Id);
        var lead = Person("LEAD", tree.Child.Id, managerId: other.Id);
        var everyone = new[] { boss, other, lead };

        var manager = ReportingLine.DirectManagerOf(lead, Map(everyone), Map(tree), ReportingLine.HoldersByPosition(everyone));

        Assert.Equal(other.Id, manager!.Id);
    }

    [Fact]
    public void Without_an_override_the_parent_holder_answers()
    {
        var tree = Tree();
        var boss = Person("BOSS", tree.Root.Id);
        var lead = Person("LEAD", tree.Child.Id);
        var everyone = new[] { boss, lead };

        var manager = ReportingLine.DirectManagerOf(lead, Map(everyone), Map(tree), ReportingLine.HoldersByPosition(everyone));

        Assert.Equal(boss.Id, manager!.Id);
    }

    [Fact]
    public void The_chain_walks_up_to_the_top_and_stops()
    {
        var tree = Tree();
        var boss = Person("BOSS", tree.Root.Id);
        var lead = Person("LEAD", tree.Child.Id);
        var analyst = Person("ANALYST", tree.Grandchild.Id);
        var everyone = new[] { boss, lead, analyst };

        var chain = ReportingLine.ChainOf(analyst, Map(everyone), Map(tree), ReportingLine.HoldersByPosition(everyone));

        Assert.Equal(new[] { lead.Id, boss.Id }, chain.Select(employee => employee.Id).ToArray());
    }

    [Fact]
    public void A_loop_in_the_overrides_ends_the_walk()
    {
        var tree = Tree();
        var first = Person("A", tree.Root.Id);
        var second = Person("B", tree.Child.Id, managerId: first.Id);
        first.ManagerId = second.Id;
        var everyone = new[] { first, second };

        var chain = ReportingLine.ChainOf(first, Map(everyone), Map(tree), ReportingLine.HoldersByPosition(everyone));

        Assert.Single(chain);
        Assert.Equal(second.Id, chain[0].Id);
    }

    [Fact]
    public void A_holder_without_a_work_email_is_not_a_manager_of_anything()
    {
        var tree = Tree();
        var held = Person("HELD", tree.Root.Id);
        held.WorkEmail = null;
        var lead = Person("LEAD", tree.Child.Id);
        var everyone = new[] { held, lead };

        var manager = ReportingLine.ManagerOf(tree.Child, ReportingLine.HoldersByPosition(everyone));

        Assert.Equal("approver", manager.Basis);
        Assert.Null(ReportingLine.DirectManagerOf(lead, Map(everyone), Map(tree), ReportingLine.HoldersByPosition(everyone)));
    }

    private static (Position Root, Position Child, Position Grandchild) Tree()
    {
        var root = new Position { UnitId = Guid.CreateVersion7(), Code = "ROOT", Title = "Raíz" };
        var child = new Position
        {
            UnitId = Guid.CreateVersion7(), Code = "CHILD", Title = "Hija", ParentPositionId = root.Id,
        };
        var grandchild = new Position
        {
            UnitId = Guid.CreateVersion7(), Code = "GRAND", Title = "Nieta", ParentPositionId = child.Id,
        };

        return (root, child, grandchild);
    }

    private static Dictionary<Guid, Position> Map((Position Root, Position Child, Position Grandchild) tree) =>
        new[] { tree.Root, tree.Child, tree.Grandchild }.ToDictionary(position => position.Id);

    private static Dictionary<Guid, Employee> Map(IEnumerable<Employee> employees) =>
        employees.ToDictionary(employee => employee.Id);

    private static Employee Person(string number, Guid positionId, Guid? managerId = null) => new()
    {
        TenantId = Guid.CreateVersion7(),
        EmployeeNumber = number,
        FullName = $"Persona {number}",
        WorkEmail = $"{number.ToLowerInvariant()}@cantera.test",
        PositionId = positionId,
        UnitId = Guid.CreateVersion7(),
        HireDate = new DateOnly(2024, 1, 1),
        ManagerId = managerId,
    };
}
