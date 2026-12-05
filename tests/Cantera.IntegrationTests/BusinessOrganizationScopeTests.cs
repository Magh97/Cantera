using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-002. The membership is the scope: a member sees the organizations it belongs to, an
/// administrator sees every organization of its tenant, and an account without membership sees
/// an empty list. The organization of another tenant never enters the query.
/// </summary>
public sealed class BusinessOrganizationScopeTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly PostgresFixture _fixture;

    public BusinessOrganizationScopeTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_member_sees_its_organizations_and_an_admin_sees_the_tenant()
    {
        using var factory = new CanteraApiFactory(_fixture);

        var first = await CreateOrganizationAsync(_fixture.Login.Id, "scope-a");
        var second = await CreateOrganizationAsync(_fixture.Login.Id, "scope-b");
        await CreateOrganizationAsync(_fixture.Globex.Id, "scope-c");

        var member = await _fixture.CreateUserAsync("scope-member@login.test", Password, RoleKeys.Recruiter);
        await AddMembershipAsync(_fixture.Login.Id, first.Id, member.Id, RoleKeys.Recruiter);

        var nobody = await _fixture.CreateUserAsync("scope-nobody@login.test", Password, RoleKeys.Requester);

        using var memberClient = await SignedInAsync(factory, member.Email);
        var memberRows = await memberClient.GetFromJsonAsync<List<OrganizationBody>>(
            "/api/v1/organizations", Json, CancellationToken.None);

        Assert.NotNull(memberRows);
        Assert.Equal(["scope-a"], memberRows.Select(row => row.Code));

        using var adminClient = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var adminRows = await adminClient.GetFromJsonAsync<List<OrganizationBody>>(
            "/api/v1/organizations", Json, CancellationToken.None);

        Assert.NotNull(adminRows);
        Assert.Equal(["scope-a", "scope-b"], adminRows.Select(row => row.Code));

        using var nobodyClient = await SignedInAsync(factory, nobody.Email);
        var nobodyRows = await nobodyClient.GetFromJsonAsync<List<OrganizationBody>>(
            "/api/v1/organizations", Json, CancellationToken.None);

        Assert.NotNull(nobodyRows);
        Assert.Empty(nobodyRows);
    }

    private async Task<Organization> CreateOrganizationAsync(Guid tenantId, string code)
    {
        var organization = new Organization
        {
            TenantId = tenantId,
            Code = code,
            Name = code,
            LegalName = $"{code}, S.A. de C.V.",
            Kind = OrganizationKinds.Client,
            CreatedAt = DateTimeOffset.UtcNow,
        };

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId);
        db.Organizations.Add(organization);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return organization;
    }

    private async Task AddMembershipAsync(Guid tenantId, Guid organizationId, Guid userId, string roleKey)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId);

        var role = await db.Roles.SingleAsync(candidate => candidate.Key == roleKey, CancellationToken.None);
        db.OrganizationMemberships.Add(new OrganizationMembership
        {
            TenantId = tenantId,
            OrganizationId = organizationId,
            UserId = userId,
            RoleId = role.Id,
            CreatedAt = DateTimeOffset.UtcNow,
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password = Password },
            CancellationToken.None);

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record OrganizationBody(Guid Id, string Code, string Name, string Kind);

    private sealed record TokenBody(string AccessToken);
}
