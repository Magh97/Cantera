using Cantera.Application.Iam;
using Cantera.Application.Iam.Login;
using Cantera.Application.Iam.Refresh;
using Cantera.Domain.Common;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// IAM-07. A refresh token is single-use; a second presentation is treated as a leak and
/// costs the whole family, including the successor the legitimate client holds. The trade
/// is deliberate: an interrupted user signs in again, an attacker with a copy gets nothing.
/// </summary>
public sealed class RefreshSessionTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";
    private static readonly DateTimeOffset Start = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);

    private readonly PostgresFixture _fixture;

    public RefreshSessionTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_refresh_rotates_the_token_and_returns_a_new_pair()
    {
        var first = await SignInAsync("rotate@login.test");

        var second = await RefreshAsync(first.RefreshToken);

        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.NotEqual(first.AccessToken, second.AccessToken);
        Assert.Equal(480 * 60, second.ExpiresIn);
    }

    [Fact]
    public async Task Reusing_a_rotated_token_revokes_the_family_and_the_successor_stops_working()
    {
        var first = await SignInAsync("reuse@login.test");
        var second = await RefreshAsync(first.RefreshToken);

        var reuse = await Assert.ThrowsAsync<DomainException>(() => RefreshAsync(first.RefreshToken));
        Assert.Equal("TOKEN_REUSED", reuse.Code);

        var successor = await Assert.ThrowsAsync<DomainException>(() => RefreshAsync(second.RefreshToken));
        Assert.Equal("TOKEN_REUSED", successor.Code);
    }

    [Fact]
    public async Task An_expired_token_is_refused_as_expired_not_as_reuse()
    {
        var first = await SignInAsync("expired@login.test");

        _fixture.Clock.Advance(TimeSpan.FromDays(31));

        var failure = await Assert.ThrowsAsync<DomainException>(() => RefreshAsync(first.RefreshToken));
        Assert.Equal("TOKEN_EXPIRED", failure.Code);
    }

    [Fact]
    public async Task An_unknown_token_answers_the_same_as_an_expired_one()
    {
        var failure = await Assert.ThrowsAsync<DomainException>(() => RefreshAsync("not-a-token"));

        Assert.Equal("TOKEN_EXPIRED", failure.Code);
    }

    private async Task<SessionPair> SignInAsync(string email)
    {
        _fixture.Clock.UtcNow = Start;
        await _fixture.CreateUserAsync(email, Password);

        await using var provider = _fixture.BuildServices();
        await using var scope = provider.CreateAsyncScope();

        var handler = scope.ServiceProvider.GetRequiredService<LoginHandler>();

        var result = await handler.HandleAsync(new LoginCommand(email, Password), CancellationToken.None);

        return result.Session
            ?? throw new InvalidOperationException("The test account must sign in with a session, not a challenge.");
    }

    private async Task<SessionPair> RefreshAsync(string refreshToken)
    {
        await using var provider = _fixture.BuildServices();
        await using var scope = provider.CreateAsyncScope();

        var handler = scope.ServiceProvider.GetRequiredService<RefreshSessionHandler>();
        return await handler.HandleAsync(new RefreshSessionCommand(refreshToken), CancellationToken.None);
    }
}
