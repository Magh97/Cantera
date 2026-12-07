using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Iam;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-109. The client role exists for the agency, is fixed and does not open the administration
/// surfaces the internal roles use.
/// </summary>
public sealed class ClientRoleTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public ClientRoleTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_client_role_is_fixed_and_cannot_open_administration()
    {
        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var role = await db.Roles.AsNoTracking()
                .SingleAsync(row => row.Key == RoleKeys.Client);
            Assert.True(role.Fixed);
            await transaction.CommitAsync();
        }

        var email = $"client-{Guid.NewGuid().ToString("N")[..6]}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Client);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None))!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var me = await client.GetFromJsonAsync<MeBody>("/api/v1/auth/me", CancellationToken.None);
        Assert.Contains(RoleKeys.Client, me!.Roles);

        var denied = await client.GetAsync("/api/v1/notification-templates", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    private sealed record TokenBody(string AccessToken);

    private sealed record MeBody(Guid Id, string Email, List<string> Roles);
}
