using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-045. A three-level tree comes back complete with its holders, a scope returns only its
/// subtree, and a scope above five hundred positions is refused with the count — a chart that
/// stops at five hundred without saying so is a chart that lies.
/// </summary>
public sealed class OrgChartTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly PostgresFixture _fixture;

    public OrgChartTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_three_level_unit_returns_the_whole_tree_with_its_positions_and_holders()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var (root, child, leaf) = await SeedTreeAsync(client, "CHART");
        await CreateEmployeeAsync(client, "CH-1", leaf);

        var chart = await client.GetFromJsonAsync<ChartBody>($"/api/v1/org-chart?unitId={root}", Json, CancellationToken.None);

        Assert.NotNull(chart);
        var rootNode = Assert.Single(chart.Roots);
        Assert.Equal(root, rootNode.Id);

        var childNode = Assert.Single(rootNode.Children);
        Assert.Equal(child, childNode.Id);

        var leafNode = Assert.Single(childNode.Children);
        Assert.Equal(leaf, leafNode.Id);

        var position = Assert.Single(leafNode.Positions);
        var holder = Assert.Single(position.Holders);
        Assert.Equal("CH-1", holder.EmployeeNumber);
    }

    [Fact]
    public async Task Scoping_to_the_middle_unit_leaves_the_parent_out()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var (_, child, leaf) = await SeedTreeAsync(client, "SCOPE");

        var chart = await client.GetFromJsonAsync<ChartBody>($"/api/v1/org-chart?unitId={child}", Json, CancellationToken.None);

        var rootNode = Assert.Single(chart!.Roots);
        Assert.Equal(child, rootNode.Id);
        Assert.Equal(leaf, Assert.Single(rootNode.Children).Id);
    }

    [Fact]
    public async Task A_scope_above_five_hundred_positions_is_refused_with_the_count()
    {
        var unit = new OrgUnit { TenantId = _fixture.Login.Id, Code = $"BIG-{Guid.NewGuid().ToString("N")[..6]}", Name = "Enorme" };

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            db.OrgUnits.Add(unit);

            for (var index = 0; index < 501; index++)
            {
                db.Positions.Add(new Position
                {
                    TenantId = _fixture.Login.Id,
                    UnitId = unit.Id,
                    Code = $"BIG-{index:D3}",
                    Title = $"Puesto {index}",
                });
            }

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var refused = await client.GetAsync($"/api/v1/org-chart?unitId={unit.Id}", CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("CHART_TOO_LARGE", body!.Code);
        Assert.Contains("501", body.Message, StringComparison.Ordinal);
        Assert.Equal("unitId", body.Field);
    }

    [Fact]
    public async Task A_terminated_employee_is_out_unless_the_chart_is_asked_for_them()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var (root, _, leaf) = await SeedTreeAsync(client, "TERMCH");
        var employeeId = await CreateEmployeeAsync(client, "CH-T", leaf);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var employee = await db.Employees.SingleAsync(candidate => candidate.Id == employeeId);
            employee.Status = EmployeeStatus.Terminated;
            employee.TerminationKind = TerminationKind.Voluntary;
            employee.TerminationDate = employee.HireDate.AddMonths(6);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var without = await client.GetFromJsonAsync<ChartBody>($"/api/v1/org-chart?unitId={root}", Json, CancellationToken.None);
        Assert.Empty(FindLeaf(without!).Positions.SelectMany(position => position.Holders));

        var with = await client.GetFromJsonAsync<ChartBody>(
            $"/api/v1/org-chart?unitId={root}&includeTerminated=true", Json, CancellationToken.None);
        Assert.Single(FindLeaf(with!).Positions.SelectMany(position => position.Holders));
    }

    private static ChartUnitNode FindLeaf(ChartBody chart)
    {
        var root = chart.Roots[0];
        var child = root.Children[0];
        return child.Children.Count > 0 ? child.Children[0] : child;
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory)
    {
        var email = $"chart-{Guid.NewGuid():N}"[..15] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None))!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<(Guid Root, Guid Child, Guid Leaf)> SeedTreeAsync(HttpClient client, string prefix)
    {
        var suffix = Guid.NewGuid().ToString("N")[..5];

        var root = await PostUnitAsync(client, $"{prefix}-{suffix}-1", $"Matriz {suffix}", null);
        var child = await PostUnitAsync(client, $"{prefix}-{suffix}-2", $"Operaciones {suffix}", root);
        var leaf = await PostUnitAsync(client, $"{prefix}-{suffix}-3", $"Almacén {suffix}", child);

        var position = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code = $"CH-{suffix}", title = $"Cargo {suffix}", unitId = leaf, singleHeadcount = false },
            CancellationToken.None);
        position.EnsureSuccessStatusCode();

        return (root, child, leaf);
    }

    private static async Task<Guid> PostUnitAsync(HttpClient client, string code, string name, Guid? parentId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/org-units", new { code, name, parentId }, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<UnitBody>(Json, CancellationToken.None))!.Id;
    }

    private static async Task<Guid> CreateEmployeeAsync(HttpClient client, string number, Guid unitId)
    {
        var positions = await client.GetFromJsonAsync<List<PositionBody>>(
            $"/api/v1/positions?active=true", Json, CancellationToken.None);
        var position = positions!.First(candidate => candidate.UnitId == unitId);

        var response = await client.PostAsJsonAsync(
            "/api/v1/employees",
            new { employeeNumber = number, fullName = $"Persona {number}", positionId = position.Id, hireDate = "2024-01-15" },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<EmployeeBody>(Json, CancellationToken.None))!.Id;
    }

    private sealed record ChartBody(List<ChartUnitNode> Roots, int TotalPositions, bool IncludeTerminated);

    private sealed record ChartUnitNode(
        Guid Id,
        string Code,
        string Name,
        Guid? ParentId,
        List<ChartPositionNode> Positions,
        List<ChartUnitNode> Children);

    private sealed record ChartPositionNode(
        Guid Id,
        string Code,
        string Title,
        Guid UnitId,
        Guid? ParentPositionId,
        bool SingleHeadcount,
        List<HolderBody> Holders);

    private sealed record HolderBody(Guid Id, string EmployeeNumber, string FullName, string Status);

    private sealed record UnitBody(Guid Id);

    private sealed record PositionBody(Guid Id, Guid UnitId);

    private sealed record EmployeeBody(Guid Id);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}

