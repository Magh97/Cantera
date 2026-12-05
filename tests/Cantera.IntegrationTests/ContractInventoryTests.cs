using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// NFR-8.2. The contract and the running application must describe the same operations. The
/// contract test catches a page that stops parsing; this test catches the other direction: a
/// route that exists and is not documented, or an operation that was written and never wired.
/// </summary>
public sealed class ContractInventoryTests : IClassFixture<PostgresFixture>
{
    private static readonly string[] Methods = ["get", "post", "put", "patch", "delete"];

    private readonly PostgresFixture _fixture;

    public ContractInventoryTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public void The_running_routes_and_the_contract_list_the_same_operations()
    {
        using var factory = new CanteraApiFactory(_fixture);

        var routes = factory.Services
            .GetRequiredService<EndpointDataSource>()
            .Endpoints
            .OfType<RouteEndpoint>()
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods
                    ?? Array.Empty<string>())
                .Select(method => $"{method.ToLowerInvariant()} {Normalize(endpoint.RoutePattern.RawText)}"))
            .ToHashSet(StringComparer.Ordinal);

        var contract = ContractOperations();

        Assert.NotEmpty(routes);
        Assert.NotEmpty(contract);

        var missingInContract = routes.Except(contract).Order(StringComparer.Ordinal).ToArray();
        var missingInRoutes = contract.Except(routes).Order(StringComparer.Ordinal).ToArray();

        Assert.True(
            missingInContract.Length == 0,
            $"routes without a contract operation: {string.Join(", ", missingInContract)}");
        Assert.True(
            missingInRoutes.Length == 0,
            $"contract operations without a route: {string.Join(", ", missingInRoutes)}");
    }

    private static string Normalize(string? route)
    {
        var normalized = (route ?? string.Empty).TrimEnd('/');

        if (normalized.StartsWith("/api/v1", StringComparison.Ordinal))
        {
            normalized = normalized["/api/v1".Length..];
        }

        normalized = Regex.Replace(normalized, @"\{([^}:]+)(:[^}]+)?\}", "{$1}");
        return normalized.ToLowerInvariant();
    }

    private static HashSet<string> ContractOperations()
    {
        var contract = new FileInfo(Path.Combine(RepositoryRoot().FullName, "docs", "api", "openapi.yaml"));
        var operations = new HashSet<string>(StringComparer.Ordinal);
        string? path = null;

        foreach (var line in File.ReadLines(contract.FullName))
        {
            if (line.StartsWith("  /", StringComparison.Ordinal) && line.EndsWith(':'))
            {
                path = line.Trim().TrimEnd(':');
                continue;
            }

            if (path is null
                || !line.StartsWith("    ", StringComparison.Ordinal)
                || line.StartsWith("      ", StringComparison.Ordinal))
            {
                continue;
            }

            var method = line.Trim().TrimEnd(':');

            if (Methods.Contains(method, StringComparer.Ordinal))
            {
                operations.Add($"{method} {path.ToLowerInvariant()}");
            }
        }

        return operations;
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
