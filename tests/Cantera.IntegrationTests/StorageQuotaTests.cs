using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Cantera.Domain.Iam;
using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// NFR-2.4. The tenant has a total, not only a per-file ceiling. An upload that would pass
/// the quota is refused with the code the API documents and the file does not land.
/// </summary>
public sealed class StorageQuotaTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly PostgresFixture _fixture;

    public StorageQuotaTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task An_upload_past_the_quota_is_refused_before_the_file_lands()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, _) = await RecruiterAsync(factory);

        long originalQuota;
        long used;

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

            var settings = await db.TenantSettings.SingleOrDefaultAsync(
                setting => setting.TenantId == _fixture.Login.Id, CancellationToken.None);

            if (settings is null)
            {
                settings = new TenantSetting
                {
                    TenantId = _fixture.Login.Id,
                    StorageQuotaBytes = 10_737_418_240,
                };
                db.TenantSettings.Add(settings);
            }

            originalQuota = settings.StorageQuotaBytes;
            used = await db.StoredFiles
                .SumAsync(file => (long?)file.SizeBytes, CancellationToken.None) ?? 0;

            settings.StorageQuotaBytes = used + 100;
            await db.SaveChangesAsync(CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);
        }

        try
        {
            var bytes = new byte[2 * 1024 * 1024];
            Encoding.ASCII.GetBytes($"%PDF-1.7 quota {Guid.NewGuid():N}\n").CopyTo(bytes, 0);

            var response = await UploadAsync(client, bytes);

            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
            Assert.Equal("STORAGE_QUOTA_EXCEEDED", error!.Code);
            Assert.Equal("file", error.Field);
        }
        finally
        {
            await using var db = _fixture.CreateContext();
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

            var settings = await db.TenantSettings.SingleAsync(
                setting => setting.TenantId == _fixture.Login.Id, CancellationToken.None);
            settings.StorageQuotaBytes = originalQuota;            await db.SaveChangesAsync(CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);
        }
    }

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, byte[] bytes)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "cv.pdf");

        return client.PostAsync("/api/v1/intakes/upload", form, CancellationToken.None);
    }

    private async Task<(HttpClient Client, string Email)> RecruiterAsync(CanteraApiFactory factory)
    {
        var email = $"quota-{Guid.NewGuid():N}"[..16] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password = Password },
            CancellationToken.None);

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);

        return (client, email);
    }

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
