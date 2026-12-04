using Cantera.Domain.Iam;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-021. The criterion is that a change applies to the next operation without a restart, which
/// is what reading the row on every use buys: the same host answers with the new value on the very
/// next call. The validations keep a bad setting out of the database instead of out of the product.
/// </summary>
public sealed class SettingsTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly PostgresFixture _fixture;

    public SettingsTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_change_applies_to_the_next_read_without_a_restart()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await AdminClientAsync(factory);

        var before = await admin.GetFromJsonAsync<SettingsBody>("/api/v1/settings", Json, CancellationToken.None);
        var next = before!.OfferValidityDays == 9 ? (short)11 : (short)9;

        var updated = await admin.PatchAsJsonAsync(
            "/api/v1/settings", new { offerValidityDays = next }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(next, (await updated.Content.ReadFromJsonAsync<SettingsBody>(Json, CancellationToken.None))!.OfferValidityDays);

        // Same process, no restart: the second read sees the row that was just written.
        var after = await admin.GetFromJsonAsync<SettingsBody>("/api/v1/settings", Json, CancellationToken.None);
        Assert.Equal(next, after!.OfferValidityDays);
    }

    [Fact]
    public async Task The_settings_start_with_the_numbers_the_table_declares()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await AdminClientAsync(factory);

        var settings = await admin.GetFromJsonAsync<SettingsBody>("/api/v1/settings", Json, CancellationToken.None);

        Assert.Equal("MXN", settings!.Currency);
        Assert.InRange(settings.OfferValidityDays, (short)1, (short)60);
        Assert.InRange(settings.RetentionMonths, (short)1, (short)120);
        Assert.InRange(settings.SlaBusinessDays, (short)1, (short)30);
        Assert.Equal(2, settings.ApprovalLevels);
    }

    [Fact]
    public async Task An_unknown_timezone_is_a_validation_refusal_on_the_field()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await AdminClientAsync(factory);

        var refused = await admin.PatchAsJsonAsync(
            "/api/v1/settings", new { timezone = "Marte/Olympus" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("timezone", body.Field);
    }

    [Fact]
    public async Task A_third_approval_level_is_refused_because_the_chain_has_two()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await AdminClientAsync(factory);

        var refused = await admin.PatchAsJsonAsync(
            "/api/v1/settings", new { approvalLevels = 3 }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("approvalLevels", body!.Field);
    }

    [Fact]
    public async Task A_recruiter_reads_the_settings_and_cannot_change_them()
    {
        await _fixture.CreateUserAsync("settings-recruiter@login.test", Password, RoleKeys.Recruiter);

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email = "settings-recruiter@login.test", password = Password }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None))!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/settings", CancellationToken.None)).StatusCode);

        var refused = await client.PatchAsJsonAsync("/api/v1/settings", new { offerValidityDays = 7 }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    [Fact]
    public async Task The_smtp_secret_is_write_only_and_a_failing_server_reports_its_code()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await AdminClientAsync(factory);
        var secret = $"smtp-{Guid.NewGuid():N}";

        var updated = await admin.PatchAsJsonAsync(
            "/api/v1/settings",
            new
            {
                smtpHost = "127.0.0.1",
                smtpPort = 1,
                smtpUser = "cantera",
                smtpSender = "cantera@example.test",
                smtpReplyTo = "reply@example.test",
                smtpSecret = secret,
                logoKey = "https://example.test/logo.png",
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        var raw = await admin.GetStringAsync("/api/v1/settings", CancellationToken.None);
        Assert.DoesNotContain(secret, raw, StringComparison.Ordinal);

        var settings = JsonSerializer.Deserialize<SettingsBody>(raw, Json)!;
        Assert.True(settings.SmtpHasSecret);
        Assert.Equal("127.0.0.1", settings.SmtpHost);
        Assert.Equal("https://example.test/logo.png", settings.LogoKey);

        var test = await admin.PostAsJsonAsync(
            "/api/v1/settings/smtp/test", new { }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, test.StatusCode);
        var result = await test.Content.ReadFromJsonAsync<SmtpTestBody>(Json, CancellationToken.None);
        Assert.False(result!.Sent);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorCode));
    }

    [Fact]
    public async Task A_test_send_without_a_server_is_a_validation_refusal()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await AdminClientAsync(factory);

        await admin.PatchAsJsonAsync(
            "/api/v1/settings",
            new
            {
                smtpHost = (string?)null,
                smtpPort = (int?)null,
                smtpUser = (string?)null,
                smtpSender = (string?)null,
                smtpReplyTo = (string?)null,
            },
            CancellationToken.None);

        var refused = await admin.PostAsJsonAsync(
            "/api/v1/settings/smtp/test", new { }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("VALIDATION_FAILED", body!.Code);
        Assert.Equal("smtpHost", body.Field);
    }

    private static async Task<HttpClient> AdminClientAsync(CanteraApiFactory factory)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = PostgresFixture.LoginEmail, password = PostgresFixture.LoginPassword },
            CancellationToken.None);

        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None))!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private sealed record SettingsBody(
        string LegalName,
        string? Rfc,
        string Timezone,
        string Currency,
        short OfferValidityDays,
        short RetentionMonths,
        short SlaBusinessDays,
        short ApprovalLevels,
        string? SmtpHost,
        int? SmtpPort,
        string? SmtpUser,
        string? SmtpSender,
        string? SmtpReplyTo,
        bool SmtpHasSecret,
        string? LogoKey);

    private sealed record SmtpTestBody(bool Sent, string? ErrorCode, string? Detail);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
