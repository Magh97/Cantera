using System.Reflection;

namespace Cantera.Domain;

/// <summary>
/// Anchor for the layering tests: they inspect the references of this assembly
/// and fail when the domain reaches for infrastructure. T-001 has no entity yet;
/// this type exists so the test has something to name.
/// </summary>
public static class DomainAssembly
{
    public static Assembly Assembly => typeof(DomainAssembly).Assembly;
}
