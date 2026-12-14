using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-124 and IAM-09. An administrator without a factor gets a ticket that only enrolls; enrollment
/// confirms with a code before storing the secret; a correct password alone gets a challenge, never
/// a session; and the ticket and the challenge are refused everywhere else.
/// </summary>
public sealed class MfaTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public MfaTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task An_administrator_enrolls_confirms_and_then_signs_in_with_the_code()
    {
        var email = await CreateUserAsync("administrator");
        using var factory = new CanteraApiFactory(_fixture, mfaRequired: true);
        using var client = factory.CreateClient();

        var first = await LoginAsync(client, email, Password);
        Assert.True(first.MfaEnrollmentRequired);
        Assert.Null(first.AccessToken);
        Assert.False(string.IsNullOrWhiteSpace(first.MfaEnrollmentToken));

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", first.MfaEnrollmentToken);

        var enrolled = await client.PostAsync("/api/v1/auth/mfa/enroll", content: null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, enrolled.StatusCode);

        var enrollment = await enrolled.Content.ReadFromJsonAsync<EnrollmentBody>(CancellationToken.None);
        Assert.NotNull(enrollment);
        Assert.False(string.IsNullOrWhiteSpace(enrollment.Secret));
        Assert.StartsWith("otpauth://totp/", enrollment.OtpauthUri, StringComparison.Ordinal);

        var code = TestTotp.Code(enrollment.Secret, _fixture.Clock.UtcNow);

        var confirmed = await client.PostAsJsonAsync(
            "/api/v1/auth/mfa/confirm",
            new { secret = enrollment.Secret, code },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);

        var again = await LoginAsync(client, email, Password);
        Assert.True(again.MfaRequired);
        Assert.Null(again.AccessToken);
        Assert.False(string.IsNullOrWhiteSpace(again.MfaChallenge));

        client.DefaultRequestHeaders.Authorization = null;

        // S-07. Confirmation consumed the current step; signing in uses the next one.
        var signInCode = TestTotp.Code(enrollment.Secret, _fixture.Clock.UtcNow.AddSeconds(30));
        var session = await VerifyAsync(client, again.MfaChallenge!, signInCode);
        Assert.False(string.IsNullOrWhiteSpace(session.AccessToken));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        var me = await client.GetAsync("/api/v1/auth/me", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task The_ticket_and_the_challenge_are_not_sessions_and_a_wrong_code_is_refused()
    {
        var email = await CreateUserAsync("administrator");
        using var factory = new CanteraApiFactory(_fixture, mfaRequired: true);
        using var client = factory.CreateClient();

        var ticket = (await LoginAsync(client, email, Password)).MfaEnrollmentToken!;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ticket);
        var refused = await client.GetAsync("/api/v1/auth/me", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        var error = await refused.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("MFA_ENROLLMENT_REQUIRED", error!.Code);

        var enrolled = await client.PostAsync("/api/v1/auth/mfa/enroll", content: null, CancellationToken.None);
        var enrollment = await enrolled.Content.ReadFromJsonAsync<EnrollmentBody>(CancellationToken.None);
        var code = TestTotp.Code(enrollment!.Secret, _fixture.Clock.UtcNow);

        await client.PostAsJsonAsync(
            "/api/v1/auth/mfa/confirm",
            new { secret = enrollment.Secret, code },
            CancellationToken.None);

        var challenge = (await LoginAsync(client, email, Password)).MfaChallenge!;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", challenge);
        var challengeAsSession = await client.GetAsync("/api/v1/auth/me", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, challengeAsSession.StatusCode);

        var wrong = await client.PostAsJsonAsync(
            "/api/v1/auth/mfa/verify",
            new { challenge, code = "000000" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        var wrongBody = await wrong.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("MFA_CODE_INVALID", wrongBody!.Code);

        // A correct code at login can issue the session directly; from there enrollment is closed.
        var signInCode = TestTotp.Code(enrollment.Secret, _fixture.Clock.UtcNow.AddSeconds(30));
        var signedIn = await LoginAsync(client, email, Password, signInCode);
        Assert.False(string.IsNullOrWhiteSpace(signedIn.AccessToken));

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", signedIn.AccessToken);

        var retry = await client.PostAsync("/api/v1/auth/mfa/enroll", content: null, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);

        var conflict = await retry.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("MFA_ALREADY_ENABLED", conflict!.Code);
    }

    [Fact]
    public async Task A_used_code_and_a_used_challenge_are_refused()
    {
        var email = await CreateUserAsync("administrator");
        using var factory = new CanteraApiFactory(_fixture, mfaRequired: true);
        using var client = factory.CreateClient();

        var ticket = (await LoginAsync(client, email, Password)).MfaEnrollmentToken!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ticket);

        var enrolled = await client.PostAsync("/api/v1/auth/mfa/enroll", content: null, CancellationToken.None);
        var enrollment = (await enrolled.Content.ReadFromJsonAsync<EnrollmentBody>(CancellationToken.None))!;
        var confirmCode = TestTotp.Code(enrollment.Secret, _fixture.Clock.UtcNow);

        var confirmed = await client.PostAsJsonAsync(
            "/api/v1/auth/mfa/confirm",
            new { secret = enrollment.Secret, code = confirmCode },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);

        client.DefaultRequestHeaders.Authorization = null;
        var challenge = (await LoginAsync(client, email, Password)).MfaChallenge!;

        // Reusing the code that confirmed enrollment is a TOTP replay.
        var replayCode = await client.PostAsJsonAsync(
            "/api/v1/auth/mfa/verify",
            new { challenge, code = confirmCode },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, replayCode.StatusCode);
        Assert.Equal(
            "MFA_CODE_INVALID",
            (await replayCode.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Code);

        // The next step opens the session and consumes the challenge.
        var nextCode = TestTotp.Code(enrollment.Secret, _fixture.Clock.UtcNow.AddSeconds(30));
        var verified = await VerifyAsync(client, challenge, nextCode);
        Assert.False(string.IsNullOrWhiteSpace(verified.AccessToken));

        // Same challenge with a fresh code after moving to the next window: the challenge is gone.
        _fixture.Clock.Advance(TimeSpan.FromSeconds(30));
        var freshCode = TestTotp.Code(enrollment.Secret, _fixture.Clock.UtcNow.AddSeconds(30));
        var reusedChallenge = await client.PostAsJsonAsync(
            "/api/v1/auth/mfa/verify",
            new { challenge, code = freshCode },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, reusedChallenge.StatusCode);
        Assert.Equal(
            "INVALID_CREDENTIALS",
            (await reusedChallenge.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Code);

        // A new challenge with the already accepted step is refused as a code replay.
        var newChallenge = (await LoginAsync(client, email, Password)).MfaChallenge!;
        var replayedStep = await client.PostAsJsonAsync(
            "/api/v1/auth/mfa/verify",
            new { challenge = newChallenge, code = nextCode },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, replayedStep.StatusCode);
        Assert.Equal(
            "MFA_CODE_INVALID",
            (await replayedStep.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!.Code);

        // The fresh step still works on the new challenge.
        var final = await VerifyAsync(client, newChallenge, freshCode);
        Assert.False(string.IsNullOrWhiteSpace(final.AccessToken));
    }

    [Fact]
    public async Task A_user_without_the_administrator_role_signs_in_without_a_factor()
    {
        var email = await CreateUserAsync("requester");
        using var factory = new CanteraApiFactory(_fixture, mfaRequired: true);
        using var client = factory.CreateClient();

        var login = await LoginAsync(client, email, Password);

        Assert.False(login.MfaRequired);
        Assert.False(login.MfaEnrollmentRequired);
        Assert.False(string.IsNullOrWhiteSpace(login.AccessToken));
    }

    private async Task<string> CreateUserAsync(string role)
    {
        var email = $"mfa-{Guid.NewGuid():N}@login.test";
        await _fixture.CreateUserAsync(email, Password, role);
        return email;
    }

    private static async Task<LoginBody> LoginAsync(
        HttpClient client, string email, string password, string? code = null)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password, code },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<LoginBody>(CancellationToken.None);
        Assert.NotNull(body);
        return body;
    }

    private static async Task<SessionBody> VerifyAsync(HttpClient client, string challenge, string code)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/mfa/verify",
            new { challenge, code },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<SessionBody>(CancellationToken.None);
        Assert.NotNull(body);
        return body;
    }

    private sealed record LoginBody(
        string? AccessToken,
        int? ExpiresIn,
        bool MfaRequired,
        bool MfaEnrollmentRequired,
        string? MfaChallenge,
        string? MfaEnrollmentToken,
        int? MfaExpiresIn);

    private sealed record SessionBody(string AccessToken);

    private sealed record EnrollmentBody(string Secret, string OtpauthUri);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
