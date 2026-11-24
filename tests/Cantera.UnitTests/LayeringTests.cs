using Cantera.Domain;

namespace Cantera.UnitTests;

/// <summary>
/// NFR-8.5, first half: the dependency graph of the assemblies is a rule, not a habit.
/// A module that references upward is caught here, before it reaches a reviewer.
/// </summary>
public sealed class LayeringTests
{
    private static readonly string[] Forbidden =
    [
        "Cantera.Api",
        "Cantera.Application",
        "Cantera.Infrastructure",
        "Cantera.Worker",
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "MailKit",
        "Serilog",
    ];

    [Fact]
    public void Domain_references_nothing_outside_the_base_class_library()
    {
        var references = DomainAssembly.Assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .OfType<string>()
            .ToArray();

        var violations = references
            .Where(name => Forbidden.Contains(name, StringComparer.Ordinal))
            .ToArray();

        Assert.True(
            violations.Length == 0,
            $"Cantera.Domain references {string.Join(", ", violations)}; the domain depends on nothing.");
    }
}
