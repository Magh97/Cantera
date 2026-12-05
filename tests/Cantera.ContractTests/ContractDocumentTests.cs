namespace Cantera.ContractTests;

/// <summary>
/// The contract is written before the code, so the harness has to reach it.
/// Every later contract test builds on this one: if the document cannot be found,
/// the suite is green for the wrong reason.
/// </summary>
public sealed class ContractDocumentTests
{
    private static readonly string[] Methods = ["get:", "post:", "put:", "patch:", "delete:"];

    [Fact]
    public void The_contract_is_reachable_from_the_test_harness()
    {
        var contract = new FileInfo(Path.Combine(RepositoryRoot().FullName, "docs", "api", "openapi.yaml"));

        Assert.True(File.Exists(contract.FullName), $"contract not found at {contract.FullName}");

        var lines = File.ReadAllLines(contract.FullName);
        var paths = lines.Count(line => line.StartsWith("  /", StringComparison.Ordinal));
        var operations = lines.Count(line => Methods.Contains(line.Trim(), StringComparer.Ordinal));

        Assert.True(paths > 0, "the contract declares no path");
        Assert.True(operations > 0, "the contract declares no operation");
    }

    [Fact]
    public void The_contract_declares_every_path_and_operation_once()
    {
        var contract = new FileInfo(Path.Combine(RepositoryRoot().FullName, "docs", "api", "openapi.yaml"));
        var lines = File.ReadAllLines(contract.FullName);

        // A duplicated path or method is a YAML duplicate key: the parser keeps one and the
        // contract silently loses an operation, which is how 132 lines became 131 operations.
        var paths = new List<string>();
        var operations = new HashSet<string>(StringComparer.Ordinal);
        string? current = null;

        foreach (var line in lines)
        {
            if (line.StartsWith("  /", StringComparison.Ordinal) && line.EndsWith(':'))
            {
                current = line.Trim();
                Assert.False(paths.Contains(current), $"the contract repeats {current}");
                paths.Add(current);
                continue;
            }

            var method = line.Trim();

            if (current is not null
                && line.StartsWith("    ", StringComparison.Ordinal)
                && !line.StartsWith("      ", StringComparison.Ordinal)
                && Methods.Contains(method, StringComparer.Ordinal))
            {
                Assert.True(
                    operations.Add($"{current} {method}"),
                    $"the contract repeats {method} under {current}");
            }
        }

        Assert.Equal(paths.Count, lines.Count(line => line.StartsWith("  /", StringComparison.Ordinal)));
        Assert.True(operations.Count > 0, "the contract declares no operation");
    }

    private static DirectoryInfo RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Cantera.sln")))
        {
            directory = directory.Parent;
        }

        Assert.True(directory is not null, "Cantera.sln was not found above the test binary");
        return directory!;
    }
}
