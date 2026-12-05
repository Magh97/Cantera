using Cantera.Application.Operations;

namespace Cantera.UnitTests;

/// <summary>
/// SYS-04. The migration history is what decides: an id the binary does not know is ahead, and the
/// same set or a smaller one is not.
/// </summary>
public sealed class SchemaGuardTests
{
    [Fact]
    public void A_database_with_an_unknown_migration_is_ahead()
    {
        var ahead = SchemaGuard.Ahead(
            ["20260101000000_First", "20270101000000_Future"],
            ["20260101000000_First"]);

        Assert.Equal(["20270101000000_Future"], ahead);
    }

    [Fact]
    public void The_same_or_an_older_database_is_not_ahead()
    {
        Assert.Empty(SchemaGuard.Ahead(
            ["20260101000000_First"],
            ["20260101000000_First", "20260201000000_Second"]));

        Assert.Empty(SchemaGuard.Ahead([], ["20260101000000_First"]));
    }
}
