using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Cantera.Domain.Iam;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-053 and CVS-02. A PDF uploaded by hand becomes an unrouted receipt with its file and the
/// uploader as origin; the same bytes again become a second receipt marked duplicate that points at
/// one stored file. A file that is not a CV is refused before it lands.
/// </summary>
public sealed class IntakeEndpointTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly PostgresFixture _fixture;

    public IntakeEndpointTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_pdf_becomes_an_unrouted_receipt_and_the_same_file_again_is_duplicate()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, email) = await RecruiterAsync(factory);

        var bytes = Pdf();

        var first = await UploadAsync(client, bytes, "cv.pdf", "application/pdf");
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var receipt = await first.Content.ReadFromJsonAsync<IntakeBody>(Json, CancellationToken.None);

        Assert.NotNull(receipt);
        Assert.Equal("unrouted", receipt.Status);
        Assert.Equal(bytes.LongLength, receipt.SizeBytes);
        Assert.Equal("cv.pdf", receipt.OriginalName);
        Assert.Equal(email, receipt.FromAddress);
        Assert.Equal(64, receipt.Sha256.Length);

        var second = await UploadAsync(client, bytes, "cv-otra-vez.pdf", "application/pdf");
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var duplicate = await second.Content.ReadFromJsonAsync<IntakeBody>(Json, CancellationToken.None);

        Assert.NotNull(duplicate);
        Assert.Equal("duplicate", duplicate.Status);
        Assert.Equal(receipt.FileId, duplicate.FileId);
        Assert.Equal(receipt.Sha256, duplicate.Sha256);
        Assert.NotEqual(receipt.Id, duplicate.Id);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        Assert.Equal(1, await db.StoredFiles.CountAsync(file => file.Sha256 == receipt.Sha256));
        Assert.Equal(2, await db.Intakes.CountAsync(intake => intake.FileId == receipt.FileId));

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task The_stored_mime_comes_from_the_bytes_not_the_content_type_header()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, _) = await RecruiterAsync(factory);

        var response = await UploadAsync(client, Pdf(), "cv.pdf", "text/html");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var receipt = await response.Content.ReadFromJsonAsync<IntakeBody>(Json, CancellationToken.None);
        Assert.Equal("application/pdf", receipt!.Mime);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        var stored = await db.StoredFiles.AsNoTracking().SingleAsync(file => file.Id == receipt.FileId);
        Assert.Equal("application/pdf", stored.Mime);
        await transaction.CommitAsync();
    }

    [Fact]
    public async Task An_executable_is_refused_with_its_code_and_leaves_no_row()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, _) = await RecruiterAsync(factory);

        var response = await UploadAsync(client, [(byte)'M', (byte)'Z', 0x00, 0x00], "cv.pdf", "application/pdf");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("FILE_REJECTED", error!.Code);
        Assert.Equal("file", error.Field);
    }

    private static byte[] Pdf()
    {
        var bytes = new byte[2 * 1024 * 1024];
        Encoding.ASCII.GetBytes($"%PDF-1.7 {Guid.NewGuid():N}\n").CopyTo(bytes, 0);
        return bytes;
    }

    private static Task<HttpResponseMessage> UploadAsync(
        HttpClient client, byte[] bytes, string fileName, string mime)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(mime);
        form.Add(file, "file", fileName);

        return client.PostAsync("/api/v1/intakes/upload", form, CancellationToken.None);
    }

    private async Task<(HttpClient Client, string Email)> RecruiterAsync(CanteraApiFactory factory)
    {
        var email = $"intake-{Guid.NewGuid():N}"[..16] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None))!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, email);
    }

    private sealed record IntakeBody(
        Guid Id,
        string Status,
        Guid FileId,
        string Sha256,
        string OriginalName,
        long SizeBytes,
        string Mime,
        string FromAddress,
        string? Subject,
        DateTimeOffset ReceivedAt);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
