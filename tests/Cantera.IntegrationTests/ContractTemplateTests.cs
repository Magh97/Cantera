using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Iam;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-069. Contract templates are RH and Administration data: one name per tenant, the four types
/// the product knows, and a retired template still answers the list.
/// </summary>
public sealed class ContractTemplateTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public ContractTemplateTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Templates_are_created_listed_and_retired_with_their_name_reserved()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var name = $"Permanente {suffix}";

        var created = await admin.PostAsJsonAsync(
            "/api/v1/contract-templates",
            new { name, contractType = "permanent", body = "Contrato individual de trabajo por tiempo indeterminado." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var template = await created.Content.ReadFromJsonAsync<TemplateBody>(CancellationToken.None);
        Assert.Equal("permanent", template!.ContractType);
        Assert.True(template.Active);

        var duplicate = await admin.PostAsJsonAsync(
            "/api/v1/contract-templates",
            new { name, contractType = "permanent", body = "Otro cuerpo suficientemente largo para pasar la regla." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var updated = await admin.PatchAsJsonAsync(
            $"/api/v1/contract-templates/{template.Id}",
            new
            {
                name,
                contractType = "temporary",
                body = "Contrato por tiempo determinado con su fecha de término.",
                active = false,
            },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var retired = await updated.Content.ReadFromJsonAsync<TemplateBody>(CancellationToken.None);
        Assert.Equal("temporary", retired!.ContractType);
        Assert.False(retired.Active);

        var list = await admin.GetFromJsonAsync<List<TemplateBody>>(
            "/api/v1/contract-templates", CancellationToken.None);
        Assert.Contains(list!, row => row.Id == template.Id && !row.Active);

        var shortName = await admin.PostAsJsonAsync(
            "/api/v1/contract-templates",
            new { name = "x", contractType = "permanent", body = "Contrato individual de trabajo por tiempo indeterminado." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, shortName.StatusCode);
    }

    [Fact]
    public async Task A_recruiter_cannot_read_or_write_the_contract_templates()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var email = $"template-recruiter-{Guid.NewGuid().ToString("N")[..6]}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);
        using var recruiter = await SignedInAsync(factory, email);

        var list = await recruiter.GetAsync("/api/v1/contract-templates", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);

        var create = await recruiter.PostAsJsonAsync(
            "/api/v1/contract-templates",
            new { name = "Ajeno", contractType = "permanent", body = "Un cuerpo que no debería crearse nunca." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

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

    private sealed record TemplateBody(Guid Id, string Name, string ContractType, bool Active);

    private sealed record TokenBody(string AccessToken);
}
