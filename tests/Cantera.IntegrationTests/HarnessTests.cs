using Cantera.Infrastructure;

namespace Cantera.IntegrationTests;

/// <summary>
/// The fixture that T-004 uses reaches PostgreSQL through the infrastructure
/// assembly. If that reference disappears, the isolation test would compile
/// against the wrong layer and quietly prove nothing.
/// </summary>
public sealed class HarnessTests
{
    [Fact]
    public void The_infrastructure_assembly_is_reachable_from_the_integration_tests()
    {
        var assembly = typeof(InfrastructureAssembly).Assembly;

        Assert.Equal("Cantera.Infrastructure", assembly.GetName().Name);
    }
}
