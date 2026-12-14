using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Cantera.IntegrationTests;

/// <summary>
/// The HTTP layer the contract declares: 200 with the pair, 401 with code and
/// correlation id. The handler tests prove the rule; this one proves the envelope,
/// which is the part a client actually reads.
/// </summary>
public sealed class LoginEndpointTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public LoginEndpointTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_wrong_password_answers_401_with_the_code_and_a_correlation_id()
    {
        await _fixture.CreateUserAsync("api-wrong@login.test", Password);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "api-wrong@login.test", password = "not-the-password" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.NotNull(body);
        Assert.Equal("INVALID_CREDENTIALS", body.Code);
        Assert.False(string.IsNullOrWhiteSpace(body.CorrelationId));
        Assert.Null(body.Field);
    }

    [Fact]
    public async Task A_valid_credential_answers_200_with_the_pair()
    {
        await _fixture.CreateUserAsync("api-valid@login.test", Password);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "api-valid@login.test", password = Password },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        Assert.NotNull(body);
        Assert.False(string.IsNullOrWhiteSpace(body.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(RefreshCookie(response)));
        Assert.Equal(480 * 60, body.ExpiresIn);
    }

    [Fact]
    public async Task Refreshing_over_HTTP_rotates_and_reuse_answers_401_with_token_reused()
    {
        await _fixture.CreateUserAsync("api-refresh@login.test", Password);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "api-refresh@login.test", password = Password },
            CancellationToken.None);
        var first = RefreshCookie(login);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", first);

        var rotated = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var second = RefreshCookie(rotated);
        Assert.NotEqual(first, second);

        // Replay the old cookie: the single-use rotation must refuse it.
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", first);

        var reuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        var refusal = await reuse.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("TOKEN_REUSED", refusal!.Code);
    }

    private static string RefreshCookie(HttpResponseMessage response)
    {
        var header = response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(value => value.StartsWith("cantera_refresh=", StringComparison.Ordinal))
            : null;

        Assert.False(string.IsNullOrWhiteSpace(header), "the response did not set the refresh cookie");
        return header!.Split(';', 2)[0];
    }

    [Fact]
    public async Task A_malformed_body_answers_422_with_a_field_instead_of_500()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        using var content = new StringContent("{email: not-json", System.Text.Encoding.UTF8, "application/json");
        var response = await client.PostAsync("/api/v1/auth/login", content, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("body", body.Field);
    }

    [Fact]
    public async Task A_locked_account_sends_retry_after_with_the_lock_remaining()
    {
        await _fixture.CreateUserAsync("api-locked@login.test", Password);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            await client.PostAsJsonAsync(
                "/api/v1/auth/login",
                new { email = "api-locked@login.test", password = "not-the-password" },
                CancellationToken.None);
        }

        var locked = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "api-locked@login.test", password = Password },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);

        var seconds = int.Parse(locked.Headers.GetValues("Retry-After").Single(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(seconds, 1, 15 * 60);
    }

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);

    private sealed record TokenBody(string AccessToken, int ExpiresIn);
}
