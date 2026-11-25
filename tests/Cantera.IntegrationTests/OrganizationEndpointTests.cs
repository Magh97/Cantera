using Cantera.Domain.Iam;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-012 through HTTP. The criterion is exact: setting a position's parent to one of its own
/// descendants returns ORG_CYCLE and leaves the line unchanged. The rest of the tests exist so
/// the refusal is not the only thing the endpoints can do.
/// </summary>
public sealed class OrganizationEndpointTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public OrganizationEndpointTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Reparenting_a_position_to_its_own_descendant_is_refused_and_the_line_is_intact()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var unit = await CreateUnitAsync(client, "CYC");
        var root = await CreatePositionAsync(client, unit, "CYC-DIR", "Dirección", null);
        var child = await CreatePositionAsync(client, unit, "CYC-OPE", "Operaciones", root);
        var grandchild = await CreatePositionAsync(client, unit, "CYC-ALM", "Almacén", child);

        // The root cannot report to the grandchild: that closes a loop.
        var refused = await client.PatchAsJsonAsync(
            $"/api/v1/positions/{root}",
            new { parentPositionId = grandchild },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("ORG_CYCLE", body!.Code);

        // And the line did not move: the root still reports to nobody.
        var positions = await client.GetFromJsonAsync<List<PositionBody>>("/api/v1/positions", CancellationToken.None);
        Assert.Null(Assert.Single(positions!, position => position.Id == root).ParentPositionId);
    }

    [Fact]
    public async Task Reparenting_a_unit_to_its_own_descendant_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var root = await CreateUnitAsync(client, "UYC-1");
        var child = await CreateUnitAsync(client, "UYC-2", root);

        var refused = await client.PatchAsJsonAsync(
            $"/api/v1/org-units/{root}",
            new { parentId = child },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("ORG_CYCLE", body!.Code);
    }

    [Fact]
    public async Task A_unit_can_move_to_the_root_with_an_explicit_null()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var root = await CreateUnitAsync(client, "ROOT");
        var child = await CreateUnitAsync(client, "CHILD", root);

        var moved = await client.PatchAsJsonAsync(
            $"/api/v1/org-units/{child}",
            new { parentId = (Guid?)null },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        var body = await moved.Content.ReadFromJsonAsync<UnitBody>(CancellationToken.None);
        Assert.Null(body!.ParentId);
    }

    [Fact]
    public async Task Renaming_without_touching_the_parent_leaves_the_parent_in_place()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var root = await CreateUnitAsync(client, "KEEP-1");
        var child = await CreateUnitAsync(client, "KEEP-2", root);

        var renamed = await client.PatchAsJsonAsync(
            $"/api/v1/org-units/{child}",
            new { name = "Nombre nuevo" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var body = await renamed.Content.ReadFromJsonAsync<UnitBody>(CancellationToken.None);
        Assert.Equal("Nombre nuevo", body!.Name);
        Assert.Equal(root, body.ParentId);
    }

    [Fact]
    public async Task Deactivating_keeps_the_row_and_its_identifiers()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        var unit = await CreateUnitAsync(client, "RET");

        var retired = await client.PatchAsJsonAsync(
            $"/api/v1/org-units/{unit}",
            new { active = false },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, retired.StatusCode);
        var body = await retired.Content.ReadFromJsonAsync<UnitBody>(CancellationToken.None);
        Assert.False(body!.Active);
        Assert.Equal(unit, body.Id);
    }

    [Fact]
    public async Task A_repeated_code_is_a_validation_refusal_on_the_field()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);

        await CreateUnitAsync(client, "DUPX");

        var repeated = await client.PostAsJsonAsync(
            "/api/v1/org-units",
            new { code = "DUPX", name = "Otra" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, repeated.StatusCode);
        var body = await repeated.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("code", body.Field);
    }

    [Fact]
    public async Task An_approver_reads_the_organization_but_cannot_change_it()
    {
        await _fixture.CreateUserAsync("org-approver@login.test", Password, RoleKeys.Approver);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await TokenAsync(client, "org-approver@login.test"));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/org-units", CancellationToken.None)).StatusCode);

        var refused = await client.PostAsJsonAsync(
            "/api/v1/org-units",
            new { code = "NOPE", name = "Sin permiso" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory)
    {
        var email = $"org-{Guid.NewGuid():N}"[..14] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await TokenAsync(client, email));

        return client;
    }

    private static async Task<string> TokenAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password = Password },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        return body!.AccessToken;
    }

    private static async Task<Guid> CreateUnitAsync(HttpClient client, string code, Guid? parentId = null)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/org-units",
            new { code, name = $"Unidad {code}", parentId },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<UnitBody>(CancellationToken.None);
        return body!.Id;
    }

    private static async Task<Guid> CreatePositionAsync(HttpClient client, Guid unitId, string code, string title, Guid? parentId)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code, title, unitId, parentPositionId = parentId },
            CancellationToken.None);

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<PositionBody>(CancellationToken.None);
        return body!.Id;
    }

    private sealed record UnitBody(Guid Id, string Code, string Name, Guid? ParentId, bool Active);

    private sealed record PositionBody(Guid Id, string Code, string Title, Guid UnitId, Guid? ParentPositionId, bool SingleHeadcount, bool Active);

    private sealed record TokenBody(string AccessToken, string RefreshToken, int ExpiresIn);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
