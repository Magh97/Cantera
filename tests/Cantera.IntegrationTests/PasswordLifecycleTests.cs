using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Iam;

namespace Cantera.IntegrationTests;

/// <summary>
/// S-06 and S-08. A session ends when its family ends: logout, a reset and a password change all
/// kill the already-issued access token on the next request instead of waiting for its eight hours.
/// A temporary password only reaches the profile and the change sheet, and an oversized password
/// never reaches the hasher.
/// </summary>
public sealed class PasswordLifecycleTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Inicial.Clave.2026!";

    private readonly PostgresFixture _fixture;

    public PasswordLifecycleTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Changing_the_password_revokes_the_other_sessions_and_the_old_password()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"change-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        using var first = await SignedInAsync(factory, email, Password);
        using var second = await SignedInAsync(factory, email, Password);

        var wrong = await first.PostAsJsonAsync(
            "/api/v1/auth/change-password",
            new { currentPassword = "No-es-la-actual.2026!", newPassword = "Nueva.Clave.2026!" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(
            "INVALID_CREDENTIALS",
            (await wrong.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Code);

        var shortNew = await first.PostAsJsonAsync(
            "/api/v1/auth/change-password",
            new { currentPassword = Password, newPassword = "corta" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, shortNew.StatusCode);

        var tooLong = await first.PostAsJsonAsync(
            "/api/v1/auth/change-password",
            new { currentPassword = Password, newPassword = new string('x', UserAccount.MaximumPasswordLength + 1) },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooLong.StatusCode);

        var repeated = await first.PostAsJsonAsync(
            "/api/v1/auth/change-password",
            new { currentPassword = Password, newPassword = Password },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, repeated.StatusCode);

        const string next = "Nueva.Clave.2026!";
        var changed = await first.PostAsJsonAsync(
            "/api/v1/auth/change-password",
            new { currentPassword = Password, newPassword = next },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var pair = await changed.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        first.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", pair!.AccessToken);

        var profile = await first.GetFromJsonAsync<ProfileBody>("/api/v1/auth/me", CancellationToken.None);
        Assert.False(profile!.MustChangePassword);

        // S-06. The other device's access token and refresh cookie are dead at once.
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await second.GetAsync("/api/v1/auth/me", CancellationToken.None)).StatusCode);
        var renew = await second.PostAsJsonAsync("/api/v1/auth/refresh", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, renew.StatusCode);

        using var oldLogin = factory.CreateClient();
        var oldAttempt = await oldLogin.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, oldAttempt.StatusCode);

        using var newLogin = await SignedInAsync(factory, email, next);
        Assert.Equal(
            HttpStatusCode.OK,
            (await newLogin.GetAsync("/api/v1/auth/me", CancellationToken.None)).StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_access_token_immediately()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"logout-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        using var client = await SignedInAsync(factory, email, Password);
        Assert.Equal(
            HttpStatusCode.OK,
            (await client.GetAsync("/api/v1/auth/me", CancellationToken.None)).StatusCode);

        var logout = await client.PostAsync("/api/v1/auth/logout", null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/v1/auth/me", CancellationToken.None)).StatusCode);
        var renew = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, renew.StatusCode);
    }

    [Fact]
    public async Task An_oversized_password_is_refused_at_sign_in()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var attempt = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = PostgresFixture.LoginEmail, password = new string('x', UserAccount.MaximumPasswordLength + 1) },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
        Assert.Equal(
            "INVALID_CREDENTIALS",
            (await attempt.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Code);
    }

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email, string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password }, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record ProfileBody(Guid Id, string Email, bool MustChangePassword, List<string> Roles);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
