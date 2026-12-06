using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Iam;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-045. The fixed approver catalogue: the Gerente de RH and the administrator write it, a unit or
/// organization scope is one, the account must hold the Aprobador role, a level repeats only across
/// scopes and deactivating keeps the row. A recruiter cannot reach it.
/// </summary>
public sealed class RequestApproverAdminTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public RequestApproverAdminTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_catalogue_creates_updates_lists_and_deactivates()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var approver = await _fixture.CreateUserAsync($"catalogue-{suffix}@login.test", Password, RoleKeys.Approver);
        var plain = await _fixture.CreateUserAsync($"plain-{suffix}@login.test", Password);
        var unit = await Created<IdBody>(admin, "/api/v1/org-units", new
        {
            code = $"AP-{suffix}",
            name = $"Unidad {suffix}",
        });

        var created = await Created<ApproverBody>(admin, "/api/v1/request-approvers", new
        {
            unitId = unit.Id,
            level = 1,
            userId = approver.Id,
        });
        Assert.Equal(unit.Id, created.UnitId);
        Assert.Equal($"Unidad {suffix}", created.UnitName);
        Assert.Equal(approver.Email, created.UserEmail);
        Assert.True(created.Active);

        var list = await admin.GetFromJsonAsync<List<ApproverBody>>(
            $"/api/v1/request-approvers?unitId={unit.Id}", CancellationToken.None);
        Assert.Contains(list!, row => row.Id == created.Id);

        var duplicate = await admin.PostAsJsonAsync("/api/v1/request-approvers", new
        {
            unitId = unit.Id,
            level = 1,
            userId = approver.Id,
        }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, duplicate.StatusCode);
        Assert.Equal("level", (await Error(duplicate)).Field);

        var withoutRole = await admin.PostAsJsonAsync("/api/v1/request-approvers", new
        {
            unitId = unit.Id,
            level = 2,
            userId = plain.Id,
        }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, withoutRole.StatusCode);
        Assert.Equal("userId", (await Error(withoutRole)).Field);

        var twoScopes = await admin.PostAsJsonAsync("/api/v1/request-approvers", new
        {
            unitId = unit.Id,
            organizationId = Guid.NewGuid(),
            level = 3,
            userId = approver.Id,
        }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, twoScopes.StatusCode);
        Assert.Equal("unitId", (await Error(twoScopes)).Field);

        var updated = await admin.PatchAsJsonAsync(
            $"/api/v1/request-approvers/{created.Id}",
            new { level = 2 },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(2, (await updated.Content.ReadFromJsonAsync<ApproverBody>(CancellationToken.None))!.Level);

        var deactivated = await admin.DeleteAsync(
            $"/api/v1/request-approvers/{created.Id}", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.False((await deactivated.Content.ReadFromJsonAsync<ApproverBody>(CancellationToken.None))!.Active);

        var after = await admin.GetFromJsonAsync<List<ApproverBody>>(
            $"/api/v1/request-approvers?unitId={unit.Id}", CancellationToken.None);
        Assert.False(after!.Single(row => row.Id == created.Id).Active);
    }

    [Fact]
    public async Task A_recruiter_cannot_reach_the_catalogue()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"approver-admin-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);
        using var recruiter = await SignedInAsync(factory, email);

        var list = await recruiter.GetAsync("/api/v1/request-approvers", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
    }

    private static async Task<T> Created<T>(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body, CancellationToken.None);
        var content = await response.Content.ReadAsStringAsync(CancellationToken.None);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {response.StatusCode} {content}");

        return (await response.Content.ReadFromJsonAsync<T>(CancellationToken.None))!;
    }

    private static async Task<ErrorBody> Error(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!;

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record IdBody(Guid Id);

    private sealed record ApproverBody(
        Guid Id,
        Guid? UnitId,
        string? UnitName,
        short Level,
        Guid UserId,
        string UserEmail,
        bool Active);

    private sealed record ErrorBody(string Code, string? Field);

    private sealed record TokenBody(string AccessToken);
}
