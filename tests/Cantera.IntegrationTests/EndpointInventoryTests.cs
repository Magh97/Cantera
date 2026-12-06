using Cantera.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// IAM-05, the half a reviewer cannot check by reading one file: every endpoint in the
/// API group must declare either the roles it accepts or that it is deliberately open.
/// Adding a route without a rule fails this test, and the test is in the build.
/// </summary>
public sealed class EndpointInventoryTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public EndpointInventoryTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public void Every_api_endpoint_declares_a_role_or_is_explicitly_anonymous()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => IsApiRoute(endpoint.RoutePattern.RawText))
            .ToList();

        Assert.NotEmpty(endpoints);

        var unguarded = endpoints
            .Where(endpoint =>
                endpoint.Metadata.GetMetadata<RoleRequirement>() is null &&
                endpoint.Metadata.GetMetadata<SignedInOnly>() is null &&
                endpoint.Metadata.GetMetadata<PortalSessionOnly>() is null &&
                endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Select(endpoint => endpoint.RoutePattern.RawText)
            .ToList();

        Assert.True(
            unguarded.Count == 0,
            $"These endpoints declare no access rule: {string.Join(", ", unguarded)}");
    }

    [Fact]
    public void The_inventory_sees_the_endpoints_it_is_supposed_to_check()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var routes = factory.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints
            .OfType<RouteEndpoint>()
            .Select(endpoint => endpoint.RoutePattern.RawText)
            .Where(IsApiRoute)
            .ToList();

        Assert.True(
            routes.Any(route => route?.TrimEnd('/').EndsWith("/auth/login", StringComparison.Ordinal) == true),
            $"Routes seen: {string.Join(" | ", routes)}");

        Assert.True(
            routes.Any(route => route?.TrimEnd('/').EndsWith("/roles", StringComparison.Ordinal) == true),
            $"Routes seen: {string.Join(" | ", routes)}");
    }

    private static bool IsApiRoute(string? rawText) =>
        rawText is not null &&
        rawText.TrimStart('/').StartsWith("api/v1", StringComparison.OrdinalIgnoreCase);
}
