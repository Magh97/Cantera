using Cantera.Application.Iam;
using Cantera.Application.Iam.Login;
using Cantera.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-005 against a real database. The clock moves instead of the test sleeping: the
/// fifteen-minute window is a measurement, and a test that waits fifteen minutes is a
/// test nobody runs.
/// </summary>
public sealed class LoginTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public LoginTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_valid_credential_returns_a_pair_and_stores_only_the_hash_of_the_refresh_token()
    {
        await _fixture.CreateUserAsync("valid@login.test", Password);

        var result = await SignInAsync("VALID@login.test", Password);

        Assert.False(string.IsNullOrWhiteSpace(result.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(result.RefreshToken));
        Assert.Equal(480 * 60, result.ExpiresIn);

        var token = new JsonWebToken(result.AccessToken);
        Assert.Equal(_fixture.Login.Id.ToString("D"), token.GetClaim("tenant_id").Value);
        Assert.Equal("valid@login.test", token.GetClaim("email").Value);

        var stored = await _fixture.ReadRefreshTokensAsync();
        var record = Assert.Single(stored, r => r.UserId == Guid.Parse(token.GetClaim("sub").Value));
        Assert.NotEqual(result.RefreshToken, record.TokenHash);
        Assert.Equal(JwtHash(result.RefreshToken), record.TokenHash);
    }

    [Fact]
    public async Task A_wrong_password_is_refused_without_saying_which_field_failed()
    {
        await _fixture.CreateUserAsync("wrong@login.test", Password);

        var failure = await Assert.ThrowsAsync<DomainException>(
            () => SignInAsync("wrong@login.test", "not-the-password"));

        Assert.Equal("INVALID_CREDENTIALS", failure.Code);

        var stored = await _fixture.ReadUserAsync("wrong@login.test");
        Assert.Equal(1, stored!.FailedAttempts);
    }

    [Fact]
    public async Task An_unknown_account_answers_with_the_same_code_as_a_wrong_password()
    {
        var failure = await Assert.ThrowsAsync<DomainException>(
            () => SignInAsync("nobody@login.test", Password));

        Assert.Equal("INVALID_CREDENTIALS", failure.Code);
    }

    [Fact]
    public async Task Five_failures_lock_the_account_and_the_sixth_attempt_is_refused_even_with_the_right_password()
    {
        await _fixture.CreateUserAsync("locked@login.test", Password);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var failure = await Assert.ThrowsAsync<DomainException>(
                () => SignInAsync("locked@login.test", "not-the-password"));
            Assert.Equal("INVALID_CREDENTIALS", failure.Code);
        }

        var refused = await Assert.ThrowsAsync<DomainException>(
            () => SignInAsync("locked@login.test", Password));

        Assert.Equal("ACCOUNT_LOCKED", refused.Code);
    }

    [Fact]
    public async Task At_minute_sixteen_the_right_password_works_again()
    {
        await _fixture.CreateUserAsync("recovering@login.test", Password);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            await Assert.ThrowsAsync<DomainException>(
                () => SignInAsync("recovering@login.test", "not-the-password"));
        }

        await Assert.ThrowsAsync<DomainException>(() => SignInAsync("recovering@login.test", Password));

        _fixture.Clock.Advance(TimeSpan.FromMinutes(16));

        var result = await SignInAsync("recovering@login.test", Password);

        Assert.False(string.IsNullOrWhiteSpace(result.AccessToken));

        var stored = await _fixture.ReadUserAsync("recovering@login.test");
        Assert.Equal(0, stored!.FailedAttempts);
        Assert.Null(stored.LockedUntil);
    }

    private async Task<SessionPair> SignInAsync(string email, string password)
    {
        await using var provider = _fixture.BuildServices();
        await using var scope = provider.CreateAsyncScope();

        var handler = scope.ServiceProvider.GetRequiredService<LoginHandler>();

        var result = await handler.HandleAsync(new LoginCommand(email, password), CancellationToken.None);

        return result.Session
            ?? throw new InvalidOperationException("The test account must sign in with a session, not a challenge.");
    }

    private static string JwtHash(string refreshToken) =>
        Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(refreshToken)));
}
