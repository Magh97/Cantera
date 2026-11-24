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
