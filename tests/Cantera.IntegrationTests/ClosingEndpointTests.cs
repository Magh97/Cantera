using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-097, CTR-01 to CTR-05. The HTTP surface the contract screen speaks: the checklist is read,
/// a document uploads as version one with its type in the query, and registration closes the
/// vacancy. Verification recomputes the stored file; a changed byte is `CONTRACT_TAMPERED`.
/// </summary>
public sealed class ClosingEndpointTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly VacancySnapshot Snapshot = new(
        "Puesto de cierre",
        "Sostener el servicio",
        "Responsable de una parte concreta del servicio.",
        30000m,
        45000m,
        1,
        ["Una responsabilidad"],
        [new VacancySkill("Inglés", false)],
        ["Identificación oficial"],
        "Puesto de cierre",
        "Unidad de cierre");

    private readonly PostgresFixture _fixture;

    public ClosingEndpointTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_checklist_blocks_registration_until_the_required_document_is_uploaded()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, seed) = await SignedInAsync(factory);

        var initial = await GetChecklistAsync(client, seed.ApplicationId);
        Assert.False(initial.Complete);
        Assert.NotEmpty(initial.MissingRequired);
        Assert.Single(initial.Items);
        Assert.True(initial.Items[0].Required);

        var upload = await UploadDocumentAsync(client, seed.ApplicationId, seed.DocumentTypeId, Pdf("documento"));
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var document = await upload.Content.ReadFromJsonAsync<DocumentBody>(Json, CancellationToken.None);
        Assert.NotNull(document);
        Assert.Equal(1, document.Version);

        var complete = await GetChecklistAsync(client, seed.ApplicationId);
        Assert.True(complete.Complete);
        Assert.Empty(complete.MissingRequired);
        var item = Assert.Single(complete.Items);
        Assert.True(item.Present);
        Assert.Equal(1, (int)item.Version!.Value);
    }

    [Fact]
    public async Task A_temporary_contract_names_its_end_and_schedules_the_employee()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, seed) = await SignedInAsync(factory);

        await UploadDocumentAsync(client, seed.ApplicationId, seed.DocumentTypeId, Pdf("documento"));
        await ScheduleAppointmentAsync(client, seed.ApplicationId);

        var response = await RegisterContractAsync(
            client, seed.ApplicationId, Pdf("temporal"), endDate: "2027-06-30", contractType: "temporary");
        var body = await response.Content.ReadAsStringAsync(CancellationToken.None);
        Assert.True(response.StatusCode == HttpStatusCode.Created, body);
        var contract = await response.Content.ReadFromJsonAsync<ContractBody>(Json, CancellationToken.None);
        Assert.Equal(new DateOnly(2027, 6, 30), contract!.EndDate);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        var application = await db.Applications.AsNoTracking()
            .SingleAsync(row => row.Id == seed.ApplicationId);
        var candidate = await db.Candidates.AsNoTracking()
            .SingleAsync(row => row.Id == application.CandidateId);
        var employee = await db.Employees.AsNoTracking()
            .SingleAsync(row => row.WorkEmail == candidate.Email);

        Assert.Equal(new DateOnly(2027, 6, 30), employee.ScheduledTerminationDate);
        Assert.Equal(Cantera.Domain.Org.TerminationKind.Involuntary, employee.ScheduledTerminationKind);
        await transaction.CommitAsync();
    }

    [Fact]
    public async Task A_temporary_contract_without_its_end_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, seed) = await SignedInAsync(factory);

        await UploadDocumentAsync(client, seed.ApplicationId, seed.DocumentTypeId, Pdf("documento"));
        await ScheduleAppointmentAsync(client, seed.ApplicationId);

        var response = await RegisterContractAsync(
            client, seed.ApplicationId, Pdf("temporal"), contractType: "temporary");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Without_a_signing_appointment_the_contract_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, seed) = await SignedInAsync(factory);

        await UploadDocumentAsync(client, seed.ApplicationId, seed.DocumentTypeId, Pdf("documento"));

        var response = await RegisterContractAsync(client, seed.ApplicationId, Pdf("firmado"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        var error = await response.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal(ErrorCodes.SigningAppointmentRequired, error!.Code);
    }

    [Fact]
    public async Task Registering_the_contract_closes_the_vacancy_and_verification_proves_the_hash()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var (client, seed) = await SignedInAsync(factory);

        await UploadDocumentAsync(client, seed.ApplicationId, seed.DocumentTypeId, Pdf("documento"));

        var appointment = await client.PostAsJsonAsync(
            $"/api/v1/applications/{seed.ApplicationId}/signing-appointments",
            new { scheduledAt = DateTimeOffset.UtcNow.AddDays(2), durationMin = 30, mode = "phone" },
            Json,
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, appointment.StatusCode);

        using var admin = factory.CreateClient();
        var adminLogin = await admin.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = PostgresFixture.LoginEmail, password = Password },
            CancellationToken.None);
        adminLogin.EnsureSuccessStatusCode();
        var adminToken = (await adminLogin.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None))!.AccessToken;
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var template = await admin.PostAsJsonAsync(
            "/api/v1/contract-templates",
            new { name = $"Permanente {Guid.NewGuid():N}"[..16], contractType = "permanent", body = "Contrato individual de trabajo por tiempo indeterminado." },
            Json,
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, template.StatusCode);
        var templateId = (await template.Content.ReadFromJsonAsync<TemplateBody>(Json, CancellationToken.None))!.Id;

        var response = await RegisterContractAsync(client, seed.ApplicationId, Pdf("firmado"), templateId);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var contract = await response.Content.ReadFromJsonAsync<ContractBody>(Json, CancellationToken.None);
        Assert.NotNull(contract);
        Assert.Equal(64, contract.ContentHash.Length);
        Assert.Equal("closed_filled", contract.VacancyStatus);
        Assert.Equal(0, contract.Openings);
        Assert.Equal(1, contract.FilledCount);
        Assert.True(contract.RequestFilled);
        Assert.Equal(templateId, contract.TemplateId);

        var verification = await client.GetFromJsonAsync<VerificationBody>(
            $"/api/v1/contracts/{contract.Id}/verify", Json, CancellationToken.None);
        Assert.NotNull(verification);
        Assert.True(verification.Matches);
        Assert.Equal(contract.ContentHash, verification.ComputedHash);

        var record = await client.GetFromJsonAsync<ContractBody>(
            $"/api/v1/contracts/{contract.Id}", Json, CancellationToken.None);
        Assert.NotNull(record);
        Assert.Equal(contract.ContentHash, record.ContentHash);

        var checklist = await GetChecklistAsync(client, seed.ApplicationId);
        Assert.Equal(contract.Id, checklist.ContractId);

        var path = StoredPath(factory, contract.ContentHash);
        await File.WriteAllBytesAsync(path, Pdf("manipulado"), CancellationToken.None);

        var tampered = await client.GetAsync($"/api/v1/contracts/{contract.Id}/verify", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, tampered.StatusCode);
        var error = await tampered.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal(ErrorCodes.ContractTampered, error!.Code);
    }

    private static string StoredPath(CanteraApiFactory factory, string hash)
    {
        using var scope = factory.Services.CreateScope();
        var storage = scope.ServiceProvider.GetRequiredService<IStorage>();
        var root = Assert.IsType<LocalFileStorage>(storage).Root;

        // The key carries the tenant prefix in hosted mode; the file name is still the hash.
        return Directory.GetFiles(root, hash, SearchOption.AllDirectories).Single();
    }

    private static async Task<ChecklistBody> GetChecklistAsync(HttpClient client, Guid applicationId)
    {
        var checklist = await client.GetFromJsonAsync<ChecklistBody>(
            $"/api/v1/applications/{applicationId}/documents", Json, CancellationToken.None);
        Assert.NotNull(checklist);
        return checklist;
    }

    private static Task<HttpResponseMessage> UploadDocumentAsync(
        HttpClient client, Guid applicationId, Guid documentTypeId, byte[] bytes)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "identificacion.pdf");

        return client.PostAsync(
            $"/api/v1/applications/{applicationId}/documents?documentTypeId={documentTypeId}",
            form,
            CancellationToken.None);
    }

    private static async Task ScheduleAppointmentAsync(HttpClient client, Guid applicationId)
    {
        var appointment = await client.PostAsJsonAsync(
            $"/api/v1/applications/{applicationId}/signing-appointments",
            new { scheduledAt = DateTimeOffset.UtcNow.AddDays(2), durationMin = 30, mode = "phone" },
            Json,
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, appointment.StatusCode);
    }

    private static Task<HttpResponseMessage> RegisterContractAsync(
        HttpClient client,
        Guid applicationId,
        byte[] bytes,
        Guid? templateId = null,
        string? endDate = null,
        string contractType = "permanent")
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "contrato.pdf");

        var query =
            $"signatureDate=2026-12-20&signerName=Ana%20Firmante&contractType={contractType}&startDate=2027-01-05";

        if (templateId is { } template)
        {
            query += $"&templateId={template}";
        }

        if (!string.IsNullOrWhiteSpace(endDate))
        {
            query += $"&endDate={endDate}";
        }

        return client.PostAsync($"/api/v1/applications/{applicationId}/contract?{query}", form, CancellationToken.None);
    }

    private async Task<(HttpClient Client, Seed Seed)> SignedInAsync(CanteraApiFactory factory)
    {
        var email = $"closing-{Guid.NewGuid():N}"[..16] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None))!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return (client, await SeedAsync($"close-{Guid.NewGuid():N}"[..20]));
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        var tenantId = _fixture.Login.Id;

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var documentType = await db.DocumentTypes.OrderBy(row => row.Key).FirstAsync();
        var actor = await db.UserAccounts.FirstAsync();

        var unit = new OrgUnit
        {
            TenantId = tenantId,
            Code = $"{prefix}-U".ToUpperInvariant()[..16],
            Name = $"Unidad {prefix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = tenantId,
            UnitId = unit.Id,
            Code = $"{prefix}-P".ToUpperInvariant()[..20],
            Title = $"Puesto {prefix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = tenantId,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Plantilla {prefix}",
            Purpose = "Sostener el servicio",
            Description = "Responsable de una parte concreta del servicio.",
            SalaryMin = Snapshot.SalaryMin,
            SalaryMax = Snapshot.SalaryMax,
            Version = 1,
        };
        db.JobTemplates.Add(template);
        await db.SaveChangesAsync();

        db.JobTemplateDocuments.Add(new JobTemplateDocument
        {
            TenantId = tenantId,
            TemplateId = template.Id,
            DocumentTypeId = documentType.Id,
            Required = true,
        });

        var request = new HeadcountRequest
        {
            TenantId = tenantId,
            Kind = RequestKind.New,
            UnitId = unit.Id,
            TemplateId = template.Id,
            PositionId = position.Id,
            Headcount = 1,
            Justification = "La plaza quedó vacante y sostiene una parte concreta del servicio.",
            BudgetMonthly = 38000m,
            FundingSource = "Presupuesto de operación",
            RequesterId = actor.Id,
            Status = RequestStatus.Approved,
        };
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();

        var vacancy = new Vacancy
        {
            TenantId = tenantId,
            RequestId = request.Id,
            TemplateId = template.Id,
            TemplateVersion = template.Version,
            TemplateSnapshot = Snapshot,
            UnitId = unit.Id,
            PositionId = position.Id,
            Openings = 1,
        };
        db.Vacancies.Add(vacancy);

        var candidate = new Candidate { TenantId = tenantId, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register("Persona Contratada", $"closing-{Guid.NewGuid():N}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = tenantId,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = stage.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();

        // V2-020. The candidate record is complete before the contract is attempted.
        var recordFile = new StoredFile
        {
            TenantId = tenantId,
            StorageKey = $"tests/{Guid.NewGuid():N}",
            Sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            SizeBytes = 128,
            Mime = "application/pdf",
            OriginalName = "identificacion.pdf",
        };
        db.StoredFiles.Add(recordFile);
        await db.SaveChangesAsync();

        var recordDocument = CandidateDocument.Create(
            tenantId, candidate.Id, documentType.Id, recordFile.Id, 1, _fixture.Clock.UtcNow);
        recordDocument.Approve(actor.Id, _fixture.Clock.UtcNow);
        db.CandidateDocuments.Add(recordDocument);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(application.Id, documentType.Id);
    }

    private static byte[] Pdf(string marker) =>
        Encoding.ASCII.GetBytes($"%PDF-1.7 documento de cierre {marker} {Guid.NewGuid():N}");

    private sealed record Seed(Guid ApplicationId, Guid DocumentTypeId);

    private sealed record ChecklistBody(
        bool Complete, ChecklistItemBody[] Items, string[] MissingRequired, Guid? ContractId);

    private sealed record ChecklistItemBody(
        Guid DocumentTypeId, string Name, bool Required, bool Present, string? FileName, short? Version);

    private sealed record DocumentBody(Guid Id, Guid DocumentTypeId, short Version, string FileName);

    private sealed record ContractBody(
        Guid Id,
        string ContentHash,
        string VacancyStatus,
        short Openings,
        short FilledCount,
        bool RequestFilled,
        Guid? TemplateId,
        DateOnly? EndDate);

    private sealed record TemplateBody(Guid Id);

    private sealed record VerificationBody(Guid ContractId, bool Matches, string RegisteredHash, string ComputedHash);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
