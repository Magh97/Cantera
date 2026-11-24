namespace Cantera.Infrastructure;

/// <summary>
/// Anchor for the infrastructure assembly: the DI composition in T-002 and every
/// adapter added later hangs off this type, so no test has to guess a name.
/// </summary>
public static class InfrastructureAssembly
{
    public static System.Reflection.Assembly Assembly => typeof(InfrastructureAssembly).Assembly;
}
