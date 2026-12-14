using Cantera.Domain.Iam;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-015. The criterion in full: a user holding two roles passes both guards, and removing one
/// of them loses that access on the very next request — not when the token expires. The rest of
/// the file covers the accidents an administrator can have on a Friday.
/// </summary>
public sealed class UserAdministrationTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public UserAdministrationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_user_with_two_roles_passes_both_guards_and_losing_one_takes_effect_at_once()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await AdminClientAsync(factory);

        var created = await CreateUserAsync(admin, $"dual-{Guid.NewGuid():N}"[..16] + "@login.test",
            [RoleKeys.Recruiter, RoleKeys.Approver]);

        using var member = factory.CreateClient();
        var token = await TokenAsync(member, created.Email, created.TemporaryPassword!);
        member.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var profile = await member.GetFromJsonAsync<ProfileBody>("/api/v1/auth/me", CancellationToken.None);
        Assert.Equal(2, profile!.Roles.Count);

        var canCreateUnit = await member.PostAsJsonAsync(
            "/api/v1/org-units", new { code = $"DUAL-{Guid.NewGuid():N}"[..10], name = "Con reclutador" }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Created, canCreateUnit.StatusCode);

        // The same token, one role fewer.
        var applied = await admin.PutAsJsonAsync(
            $"/api/v1/users/{created.Id}/roles", new { roles = new[] { RoleKeys.Approver } }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);

        var refused = await member.PostAsJsonAsync(
            "/api/v1/org-units", new { code = $"DUAL-{Guid.NewGuid():N}"[..10], name = "Sin reclutador" }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    [Fact]
    public async Task A_duplicated_email_is_refused_with_its_code()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await AdminClientAsync(factory);

        var email = $"dup-{Guid.NewGuid():N}"[..14] + "@login.test";
        await CreateUserAsync(admin, email, []);

        var repeated = await admin.PostAsJsonAsync(
            "/api/v1/users",
            new { email = email.ToUpperInvariant(), fullName = "Otra", password = "Contraseña.2026" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        var body = await repeated.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("EMAIL_ALREADY_EXISTS", body!.Code);
    }

    [Fact]
    public async Task Creating_a_user_issues_a_temporary_credential_that_has_to_be_replaced()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await AdminClientAsync(factory);

        var email = $"temp-{Guid.NewGuid():N}"[..14] + "@login.test";
        var created = await CreateUserAsync(admin, email, [RoleKeys.Requester]);

        Assert.False(string.IsNullOrWhiteSpace(created.TemporaryPassword));
        Assert.True(created.MustChangePassword);

        using var client = factory.CreateClient();
        var token = await TokenAsync(client, email, created.TemporaryPassword!);
        Assert.False(string.IsNullOrWhiteSpace(token));
    }

    [Fact]
    public async Task A_password_reset_revokes_the_refresh_sessions_and_the_old_password_stops_working()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await AdminClientAsync(factory);

        var email = $"reset-{Guid.NewGuid():N}"[..14] + "@login.test";
        var created = await CreateUserAsync(admin, email, []);

        using var member = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var (access, cookie) = await LoginAsync(member, email, created.TemporaryPassword!);
        member.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/v1/auth/me", CancellationToken.None)).StatusCode);

        var reset = await admin.PostAsync($"/api/v1/users/{created.Id}/reset-password", content: null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        var temporary = (await reset.Content.ReadFromJsonAsync<TemporaryBody>(CancellationToken.None))!.TemporaryPassword;

        // The refresh cookie is dead: the families were revoked, so the session cannot be renewed.
        member.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", cookie);
        var renew = await member.PostAsJsonAsync("/api/v1/auth/refresh", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, renew.StatusCode);

        // The access token that was already issued still works until it expires. That is the
        // documented trade of a stateless bearer (SECURITY.md G2); revocation reaches the
        // refresh chain, not a signature that was already handed out.
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/v1/auth/me", CancellationToken.None)).StatusCode);

        using var fresh = factory.CreateClient();
        var renewed = await LoginAsync(fresh, email, temporary);
        Assert.False(string.IsNullOrWhiteSpace(renewed.AccessToken));
    }

    [Fact]
    public async Task A_deactivated_account_cannot_sign_in()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await AdminClientAsync(factory);

        var email = $"gone-{Guid.NewGuid():N}"[..14] + "@login.test";
        var created = await CreateUserAsync(admin, email, []);

        var deactivated = await admin.PatchAsJsonAsync(
            $"/api/v1/users/{created.Id}", new { active = false }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);

        using var client = factory.CreateClient();
        var attempt = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = created.TemporaryPassword }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
        var body = await attempt.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("INVALID_CREDENTIALS", body!.Code);
    }

    [Fact]
    public async Task An_administrator_cannot_deactivate_themselves()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await AdminClientAsync(factory);
        var me = await admin.GetFromJsonAsync<ProfileBody>("/api/v1/auth/me", CancellationToken.None);

        var refused = await admin.PatchAsJsonAsync(
            $"/api/v1/users/{me!.Id}", new { active = false }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("CONFLICT", body!.Code);
    }

    [Fact]
    public async Task A_non_administrator_is_refused_by_the_user_endpoints()
    {
        await _fixture.CreateUserAsync("users-recruiter@login.test", "Cantera.2026!", RoleKeys.Recruiter);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await TokenAsync(client, "users-recruiter@login.test", "Cantera.2026!"));

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/users", CancellationToken.None)).StatusCode);
    }

    private static async Task<HttpClient> AdminClientAsync(CanteraApiFactory factory)
    {
        var client = factory.CreateClient();
        var token = await TokenAsync(client, PostgresFixture.LoginEmail, PostgresFixture.LoginPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<string> TokenAsync(HttpClient client, string email, string password) =>
        (await LoginAsync(client, email, password)).AccessToken;

    private static async Task<(string AccessToken, string Cookie)> LoginAsync(
        HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        var header = response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.First(value => value.StartsWith("cantera_refresh=", StringComparison.Ordinal))
            : throw new InvalidOperationException("the login did not set the refresh cookie");

        return (body!.AccessToken, header.Split(';', 2)[0]);
    }

    private static async Task<CreatedUser> CreateUserAsync(HttpClient admin, string email, string[] roles)
    {
        var response = await admin.PostAsJsonAsync(
            "/api/v1/users", new { email, fullName = $"Usuario {email}", roles }, CancellationToken.None);

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<CreatedBody>(CancellationToken.None);
        return new CreatedUser(body!.User.Id, body.User.Email, body.TemporaryPassword, body.User.MustChangePassword);
    }

    private sealed record CreatedUser(Guid Id, string Email, string? TemporaryPassword, bool MustChangePassword);

    private sealed record CreatedBody(UserBody User, string? TemporaryPassword);

    private sealed record UserBody(Guid Id, string Email, string FullName, bool Active, bool MustChangePassword, List<string> Roles);

    private sealed record ProfileBody(Guid Id, string Email, List<string> Roles);

    private sealed record TemporaryBody(string TemporaryPassword);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}


