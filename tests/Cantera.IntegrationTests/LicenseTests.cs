using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Licensing;
using Cantera.Infrastructure.Licensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-122, TEN-05 and ADR-0005. The licence is read from disk and verified with the vendor's public
/// key: a valid file reports its seats and dates, and an expired, tampered, foreign or wrongly
/// signed one blocks sign-in with LICENSE_INVALID without opening a connection. A missing file is
/// unlicensed, not invalid, so a fresh install can be activated.
/// </summary>
public sealed class LicenseTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public LicenseTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public void A_valid_file_reports_its_seats_and_dates()
    {
        var issued = TestLicense.Today.AddDays(-10);
        var expires = TestLicense.Today.AddDays(30);
        var path = TestLicense.Create("acme", issued, expires, seats: 40);

        var status = Reader(path, slug: "acme").Read();

        Assert.Equal(LicenseState.Valid, status.State);
        Assert.Equal(40, status.Seats);
        Assert.Equal(issued, status.IssuedOn);
        Assert.Equal(expires, status.ExpiresOn);
        Assert.Equal("acme", status.Tenant);
        Assert.False(status.BlocksSignIn);
        Assert.Null(status.Code);
    }

    [Fact]
    public void An_expired_file_blocks_with_license_invalid()
    {
        var path = TestLicense.Create("acme", TestLicense.Today.AddYears(-2), TestLicense.Today.AddDays(-1));

        var status = Reader(path, slug: "acme").Read();

        Assert.Equal(LicenseState.Expired, status.State);
        Assert.True(status.BlocksSignIn);
        Assert.Equal("LICENSE_INVALID", status.Code);
        Assert.Contains("expired", status.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_file_that_is_not_signed_blocks_with_license_invalid()
    {
        var path = TestLicense.Create("acme", TestLicense.Today.AddDays(-1), TestLicense.Today.AddDays(10));
        TestLicense.Tamper(path);

        var status = Reader(path, slug: "acme").Read();

        Assert.Equal(LicenseState.Invalid, status.State);
        Assert.True(status.BlocksSignIn);
        Assert.Equal("LICENSE_INVALID", status.Code);
    }

    [Fact]
    public void A_file_signed_for_another_tenant_blocks_with_license_invalid()
    {
        var path = TestLicense.Create("globex", TestLicense.Today.AddDays(-1), TestLicense.Today.AddDays(10));

        var status = Reader(path, slug: "acme").Read();

        Assert.Equal(LicenseState.Invalid, status.State);
        Assert.Contains("another installation", status.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_signed_with_another_key_blocks_with_license_invalid()
    {
        using var stranger = new LicenseSigner();
        var path = stranger.Write(
            TestLicense.MissingPath(), "acme", TestLicense.Today.AddDays(-1), TestLicense.Today.AddDays(10));

        var status = Reader(path, slug: "acme").Read();

        Assert.Equal(LicenseState.Invalid, status.State);
        Assert.Equal("LICENSE_INVALID", status.Code);
    }

    [Fact]
    public void A_file_that_starts_in_the_future_blocks_until_its_day()
    {
        var path = TestLicense.Create("acme", TestLicense.Today.AddDays(1), TestLicense.Today.AddDays(30));

        var status = Reader(path, slug: "acme").Read();

        Assert.Equal(LicenseState.NotYetValid, status.State);
        Assert.True(status.BlocksSignIn);
    }

    [Fact]
    public void A_missing_file_is_unlicensed_and_does_not_block()
    {
        var status = Reader(TestLicense.MissingPath(), slug: "acme").Read();

        Assert.Equal(LicenseState.Unlicensed, status.State);
        Assert.False(status.BlocksSignIn);
        Assert.Null(status.Code);
    }

    [Fact]
    public async Task GET_license_reports_the_valid_install()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await SignInAsync(client));

        var response = await client.GetAsync("/api/v1/license", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<LicenseBody>(CancellationToken.None);
        Assert.NotNull(body);
        Assert.Equal("valid", body.State);
        Assert.False(body.BlocksSignIn);
        Assert.Equal(25, body.Seats);
        Assert.False(string.IsNullOrWhiteSpace(body.Key));
        Assert.NotNull(body.IssuedOn);
        Assert.NotNull(body.ExpiresOn);
        Assert.Null(body.Code);
    }

    [Fact]
    public async Task Activation_stores_the_file_and_the_record()
    {
        var path = TestLicense.MissingPath();
        var documentPath = TestLicense.Create("login", TestLicense.Today.AddDays(-1), TestLicense.Today.AddDays(365), seats: 30);
        var document = await File.ReadAllTextAsync(documentPath);

        using var factory = new CanteraApiFactory(_fixture, licensePath: path);
        using var client = factory.CreateClient();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await SignInAsync(client));

        var before = await client.GetFromJsonAsync<LicenseBody>("/api/v1/license", CancellationToken.None);
        Assert.Equal("unlicensed", before!.State);

        var response = await client.PostAsJsonAsync(
            "/api/v1/license/activate", new { document }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var activated = await response.Content.ReadFromJsonAsync<LicenseBody>(CancellationToken.None);
        Assert.NotNull(activated);
        Assert.Equal("valid", activated.State);
        Assert.Equal(30, activated.Seats);

        Assert.True(File.Exists(path));

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var row = await db.Licenses.SingleAsync(candidate => candidate.TenantId == _fixture.Login.Id);
        Assert.Equal(activated.Key, row.LicenseKey);
        Assert.Equal(30, row.Seats);
        Assert.NotNull(row.ActivatedAt);
        Assert.NotEmpty(row.Signature);

        await transaction.CommitAsync();

        var after = await client.GetFromJsonAsync<LicenseBody>("/api/v1/license", CancellationToken.None);
        Assert.Equal("valid", after!.State);
    }

    [Fact]
    public async Task A_tampered_document_is_refused_and_the_stored_file_does_not_change()
    {
        var path = TestLicense.Create("login", TestLicense.Today.AddDays(-1), TestLicense.Today.AddDays(30));
        var original = await File.ReadAllTextAsync(path);

        using var factory = new CanteraApiFactory(_fixture, licensePath: path);
        using var client = factory.CreateClient();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await SignInAsync(client));

        var response = await client.PostAsJsonAsync(
            "/api/v1/license/activate",
            new { document = TestLicense.TamperText(original) },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var error = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.NotNull(error);
        Assert.Equal("LICENSE_INVALID", error.Code);

        Assert.Equal(original, await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task Activation_without_a_document_is_a_field_error()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await SignInAsync(client));

        var response = await client.PostAsJsonAsync(
            "/api/v1/license/activate", new { document = "" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        var error = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.NotNull(error);
        Assert.Equal("VALIDATION_FAILED", error.Code);
        Assert.Equal("document", error.Field);
    }

    [Fact]
    public async Task Activation_requires_a_session()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/license/activate", new { document = "{}" }, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_expired_licence_refuses_sign_in_with_license_invalid()
    {
        var path = TestLicense.Create("login", TestLicense.Today.AddYears(-2), TestLicense.Today.AddDays(-1));

        using var factory = new CanteraApiFactory(_fixture, licensePath: path);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = PostgresFixture.LoginEmail, password = PostgresFixture.LoginPassword },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.NotNull(body);
        Assert.Equal("LICENSE_INVALID", body.Code);
        Assert.False(string.IsNullOrWhiteSpace(body.CorrelationId));
    }

    [Fact]
    public async Task An_unlicensed_install_signs_in_so_it_can_be_activated()
    {
        using var factory = new CanteraApiFactory(_fixture, licensePath: TestLicense.MissingPath());
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = PostgresFixture.LoginEmail, password = PostgresFixture.LoginPassword },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_license_status_requires_a_session()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/license", CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private FileLicenseStatusReader Reader(string path, string slug) =>
        new(
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["License:Path"] = path,
                    ["License:PublicKey"] = TestLicense.PublicKey,
                    ["Tenant:Slug"] = slug,
                })
                .Build(),
            _fixture.Clock);

    private static async Task<string> SignInAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = PostgresFixture.LoginEmail, password = PostgresFixture.LoginPassword },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        return body!.AccessToken;
    }

    private sealed record TokenBody(string AccessToken);

    private sealed record LicenseBody(
        string State,
        string? Key,
        bool BlocksSignIn,
        int? Seats,
        DateOnly? IssuedOn,
        DateOnly? ExpiresOn,
        string? Tenant,
        string? Code,
        string? Detail);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
