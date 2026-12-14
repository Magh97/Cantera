using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Application.Abstractions;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Iam;
using Cantera.Domain.Interviews;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-060. One finalist per application walks proposed → confirmed → validated; an invalid transition
/// and a second proposal conflict, validating needs RH or Administration, and a rejection needs a
/// reason of ten characters.
/// </summary>
public sealed class FinalistTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public FinalistTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_finalist_walks_its_states_and_refuses_the_invalid_ones()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var seed = await SeedAsync();

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var requesterEmail = $"finalist-requester-{suffix}@login.test";
        await _fixture.CreateUserAsync(requesterEmail, Password, RoleKeys.Recruiter);
        using var requester = await SignedInAsync(factory, requesterEmail);

        var noneResponse = await admin.GetAsync(
            $"/api/v1/applications/{seed.First}/finalist", CancellationToken.None);
        Assert.True(
            noneResponse.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent,
            $"GET finalist answered {noneResponse.StatusCode}.");

        var proposed = await requester.PostAsJsonAsync(
            $"/api/v1/applications/{seed.First}/finalist", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, proposed.StatusCode);
        var finalist = await proposed.Content.ReadFromJsonAsync<FinalistBody>(CancellationToken.None);
        Assert.Equal("proposed", finalist!.Status);

        var again = await admin.PostAsJsonAsync(
            $"/api/v1/applications/{seed.First}/finalist", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var confirmed = await admin.PostAsJsonAsync(
            $"/api/v1/finalists/{finalist.Id}/confirm", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Equal("confirmed", (await Body(confirmed)).Status);

        var requesterValidate = await requester.PostAsJsonAsync(
            $"/api/v1/finalists/{finalist.Id}/validate", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, requesterValidate.StatusCode);

        var requesterChecklist = await requester.GetAsync(
            $"/api/v1/applications/{seed.First}/finalist/checklist", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, requesterChecklist.StatusCode);

        var validated = await admin.PostAsJsonAsync(
            $"/api/v1/finalists/{finalist.Id}/validate", new { }, CancellationToken.None);
        Assert.True(validated.StatusCode == HttpStatusCode.OK, await validated.Content.ReadAsStringAsync(CancellationToken.None));
        Assert.Equal("validated", (await Body(validated)).Status);

        var checklist = await admin.GetFromJsonAsync<ChecklistBody>(
            $"/api/v1/applications/{seed.First}/finalist/checklist", CancellationToken.None);
        Assert.NotNull(checklist);
        Assert.True(checklist.Ready);
        Assert.Equal(9, checklist.Items.Count);
        Assert.All(checklist.Items, item => Assert.True(item.Ready, item.Name));

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            Assert.True(await db.InAppNotifications.AsNoTracking()
                .AnyAsync(row => row.TemplateKey == "finalist.proposed" && row.SubjectRef == seed.First));
            Assert.True(await db.NotificationLog.AsNoTracking()
                .AnyAsync(row => row.TemplateKey == "finalist.validated" && row.SubjectRef == seed.First));
            await transaction.CommitAsync();
        }

        var lateRejection = await admin.PostAsJsonAsync(
            $"/api/v1/finalists/{finalist.Id}/reject",
            new { reason = "Ya no es candidato." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, lateRejection.StatusCode);

        var second = await admin.PostAsJsonAsync(
            $"/api/v1/applications/{seed.Second}/finalist", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var rejected = await second.Content.ReadFromJsonAsync<FinalistBody>(CancellationToken.None);

        var shortReason = await admin.PostAsJsonAsync(
            $"/api/v1/finalists/{rejected!.Id}/reject", new { reason = "corto" }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, shortReason.StatusCode);

        var rejection = await admin.PostAsJsonAsync(
            $"/api/v1/finalists/{rejected.Id}/reject",
            new { reason = "El cliente eligió a otra persona." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, rejection.StatusCode);
        Assert.Equal("rejected", (await Body(rejection)).Status);
    }

    [Fact]
    public async Task The_comparison_proposes_the_finalist_and_a_rejection_returns_the_application()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var seed = await SeedAsync();

        Guid interviewStageId;

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

            var finalistStage = await db.PipelineStages.SingleAsync(stage => stage.Key == "finalist");
            var interviewStage = await db.PipelineStages.SingleAsync(stage => stage.Key == "interview");
            var application = await db.Applications.SingleAsync(row => row.Id == seed.First);

            application.PreviousStageId = interviewStage.Id;
            application.CurrentStageId = finalistStage.Id;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();

            interviewStageId = interviewStage.Id;
        }

        var before = await admin.GetFromJsonAsync<ComparisonBody>(
            $"/api/v1/vacancies/{seed.VacancyId}/finalists", CancellationToken.None);
        var column = Assert.Single(before!.Finalists);
        Assert.Null(column.FinalistId);
        Assert.Null(column.FinalistStatus);

        var proposed = await admin.PostAsJsonAsync(
            $"/api/v1/applications/{seed.First}/finalist", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, proposed.StatusCode);
        var finalist = await proposed.Content.ReadFromJsonAsync<FinalistBody>(CancellationToken.None);

        var after = await admin.GetFromJsonAsync<ComparisonBody>(
            $"/api/v1/vacancies/{seed.VacancyId}/finalists", CancellationToken.None);
        var proposedColumn = Assert.Single(after!.Finalists);
        Assert.Equal(finalist!.Id, proposedColumn.FinalistId);
        Assert.Equal("proposed", proposedColumn.FinalistStatus);

        var tokens = factory.Services.GetRequiredService<ISessionTokens>();
        var session = tokens.IssuePortal(seed.CandidateId, _fixture.Login.Id);
        using var portal = factory.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        var recordResponse = await portal.GetAsync("/api/v1/portal/record", CancellationToken.None);
        var recordText = await recordResponse.Content.ReadAsStringAsync(CancellationToken.None);
        Assert.True(recordResponse.IsSuccessStatusCode, recordText);

        using var document = System.Text.Json.JsonDocument.Parse(recordText);
        Assert.Equal(
            "proposed",
            document.RootElement.GetProperty("finalist").GetProperty("status").GetString());

        var rejection = await admin.PostAsJsonAsync(
            $"/api/v1/finalists/{finalist.Id}/reject",
            new { reason = "No pasó la última entrevista." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, rejection.StatusCode);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var application = await db.Applications.AsNoTracking()
                .SingleAsync(row => row.Id == seed.First);

            Assert.Equal(interviewStageId, application.CurrentStageId);

            var timeline = await db.CandidateEvents.AsNoTracking()
                .SingleAsync(row => row.CandidateId == seed.CandidateId && row.Kind == "finalist_rejected");
            Assert.Equal(
                "No pasó la última entrevista.",
                timeline.Payload["reason"]?.GetValue<string>());

            var audit = await db.AuditLog.AsNoTracking()
                .SingleAsync(row => row.Entity == "finalist"
                    && row.EntityId == finalist.Id
                    && row.Action == "reject");
            Assert.Equal("No pasó la última entrevista.", audit.Reason);

            Assert.True(await db.ProcessEvents.AsNoTracking()
                .AnyAsync(row => row.Entity == "finalist"
                    && row.EntityId == finalist.Id
                    && row.Action == "finalist.proposed"));
            Assert.True(await db.ProcessEvents.AsNoTracking()
                .AnyAsync(row => row.Entity == "finalist"
                    && row.EntityId == finalist.Id
                    && row.Action == "finalist.rejected"));

            await transaction.CommitAsync();
        }
    }

    [Fact]
    public async Task The_portal_reads_the_signing_appointment_and_the_contract()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var seed = await SeedAsync();

        var appointment = await admin.PostAsJsonAsync(
            $"/api/v1/applications/{seed.First}/signing-appointments",
            new { scheduledAt = DateTimeOffset.UtcNow.AddDays(2), durationMin = 30, mode = "phone" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, appointment.StatusCode);

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("%PDF-1.7 contrato del portal"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "contrato.pdf");

        var registered = await admin.PostAsync(
            $"/api/v1/applications/{seed.First}/contract?signatureDate=2026-12-20&signerName=Ana%20Firmante&contractType=permanent&startDate=2027-01-05",
            form,
            CancellationToken.None);
        var body = await registered.Content.ReadAsStringAsync(CancellationToken.None);
        Assert.True(registered.IsSuccessStatusCode, body);

        var tokens = factory.Services.GetRequiredService<ISessionTokens>();
        var session = tokens.IssuePortal(seed.CandidateId, _fixture.Login.Id);
        using var portal = factory.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        using var document = System.Text.Json.JsonDocument.Parse(
            await portal.GetStringAsync("/api/v1/portal/contract", CancellationToken.None));
        var root = document.RootElement;

        Assert.Equal(seed.First, root.GetProperty("applicationId").GetGuid());
        Assert.Equal("completed", root.GetProperty("appointment").GetProperty("status").GetString());
        Assert.Equal("permanent", root.GetProperty("contract").GetProperty("contractType").GetString());
        Assert.Equal("2027-01-05", root.GetProperty("contract").GetProperty("startDate").GetString());
    }

    [Fact]
    public async Task A_required_document_without_its_upload_blocks_the_validation()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var seed = await SeedAsync();

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var type = await db.DocumentTypes.AsNoTracking().OrderBy(row => row.Key).FirstAsync();
            db.JobTemplateDocuments.Add(new JobTemplateDocument
            {
                TenantId = _fixture.Login.Id,
                TemplateId = seed.TemplateId,
                DocumentTypeId = type.Id,
                Required = true,
            });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        var proposed = await admin.PostAsJsonAsync(
            $"/api/v1/applications/{seed.First}/finalist", new { }, CancellationToken.None);
        var finalist = await proposed.Content.ReadFromJsonAsync<FinalistBody>(CancellationToken.None);
        await admin.PostAsJsonAsync($"/api/v1/finalists/{finalist!.Id}/confirm", new { }, CancellationToken.None);

        var blocked = await admin.PostAsJsonAsync(
            $"/api/v1/finalists/{finalist.Id}/validate", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blocked.StatusCode);

        var checklist = await admin.GetFromJsonAsync<ChecklistBody>(
            $"/api/v1/applications/{seed.First}/finalist/checklist", CancellationToken.None);
        Assert.False(checklist!.Ready);
        Assert.False(checklist.Items.Single(item => item.Key == "documents").Ready);
    }

    private async Task<Seed> SeedAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var admin = await db.UserAccounts.SingleAsync(row => row.Email == PostgresFixture.LoginEmail);
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var unit = new OrgUnit { TenantId = _fixture.Login.Id, Code = $"FI-{suffix}", Name = $"Unidad {suffix}" };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"FI-{suffix}-P",
            Title = $"Puesto {suffix}",
            SingleHeadcount = false,
        };
        db.Positions.Add(position);
        await db.SaveChangesAsync();

        var template = new JobTemplate
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            PositionId = position.Id,
            Name = $"Plantilla {suffix}",
            Purpose = "Sostener el servicio",
            Description = "Responsable de una parte concreta del servicio.",
            SalaryMin = 30000m,
            SalaryMax = 45000m,
            Version = 1,
        };
        db.JobTemplates.Add(template);

        var request = new HeadcountRequest
        {
            TenantId = _fixture.Login.Id,
            Kind = RequestKind.New,
            UnitId = unit.Id,
            TemplateId = template.Id,
            PositionId = position.Id,
            Headcount = 2,
            TargetStartDate = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime).AddDays(30),
            Justification = "La plaza quedó vacante y sostiene una parte concreta del servicio.",
            BudgetMonthly = 38000m,
            FundingSource = "Presupuesto de operación",
            RequesterId = admin.Id,
        };
        db.HeadcountRequests.Add(request);
        await db.SaveChangesAsync();

        var vacancy = new Vacancy
        {
            TenantId = _fixture.Login.Id,
            RequestId = request.Id,
            TemplateId = template.Id,
            TemplateVersion = template.Version,
            TemplateSnapshot = VacancySnapshot.Empty,
            UnitId = unit.Id,
            PositionId = position.Id,
            Openings = 2,
        };
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync();

        var applications = new List<Guid>();
        var candidateIds = new List<Guid>();

        for (var index = 0; index < 2; index++)
        {
            var candidate = new Candidate
            {
                TenantId = _fixture.Login.Id,
                LastActivityAt = _fixture.Clock.UtcNow,
            };
            candidate.Register(
                $"Finalista {suffix} {index}", $"finalist-{suffix}-{index}@example.test", phone: null);
            db.Candidates.Add(candidate);
            await db.SaveChangesAsync();

            var application = new CandidateApplication
            {
                TenantId = _fixture.Login.Id,
                VacancyId = vacancy.Id,
                CandidateId = candidate.Id,
                CurrentStageId = stage.Id,
                SourceChannelId = channel.Id,
                ScreeningResult = ScreeningResult.Passed,
            };
            db.Applications.Add(application);
            await db.SaveChangesAsync();

            await SeedChecklistAsync(db, candidate.Id, application.Id, admin.Id);
            applications.Add(application.Id);
            candidateIds.Add(candidate.Id);
        }

        await transaction.CommitAsync();

        return new Seed(applications[0], applications[1], template.Id, vacancy.Id, candidateIds[0]);
    }

    private async Task SeedChecklistAsync(CanteraDbContext db, Guid candidateId, Guid applicationId, Guid actorId)
    {
        var sensitive = new SensitiveData(new AesSecretProtector(PostgresFixture.SigningKey), PostgresFixture.SigningKey);
        const string curp = "GALM900515HDFRZSA1";

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            insert into candidate_profile (
                id, tenant_id, candidate_id, curp_hash, curp_ciphertext, nss_ciphertext, birth_date,
                street, exterior_number, neighborhood, city, state, postal_code,
                emergency_name, emergency_relationship, emergency_phone, created_at, updated_at)
            values (
                gen_random_uuid(), {_fixture.Login.Id}, {candidateId},
                {sensitive.Hash(curp)}, {sensitive.Protect(curp)}, {sensitive.Protect("12345678901")},
                '1990-05-15',
                'Calle', '1', 'Centro', 'Ciudad de México', 'Ciudad de México', '01000',
                'Ana', 'Madre', '5555555555', now(), now())
            """);

        var questionnaire = await db.HealthQuestionnaires
            .SingleAsync(row => row.Status == Cantera.Domain.Health.HealthQuestionnaireStatus.Published);
        var questions = await db.HealthQuestions
            .Where(row => row.QuestionnaireId == questionnaire.Id && row.Active)
            .ToListAsync();
        var questionIds = questions.Select(row => row.Id).ToList();
        var options = await db.HealthOptions
            .Where(row => questionIds.Contains(row.QuestionId))
            .ToListAsync();

        var now = _fixture.Clock.UtcNow;

        foreach (var question in questions)
        {
            db.HealthAnswers.Add(new Cantera.Domain.Health.HealthAnswer
            {
                TenantId = _fixture.Login.Id,
                CandidateId = candidateId,
                QuestionnaireId = questionnaire.Id,
                QuestionId = question.Id,
                OptionId = options.First(row => row.QuestionId == question.Id).Id,
                SubmittedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        db.Interviews.Add(new Interview
        {
            TenantId = _fixture.Login.Id,
            ApplicationId = applicationId,
            ScheduledAt = now.AddDays(-2),
            DurationMin = 45,
            Mode = InterviewMode.Video,
            Status = InterviewStatus.Completed,
            Result = InterviewResult.Passed,
            ResultedAt = now.AddDays(-2),
            ResultedBy = actorId,
            CreatedBy = actorId,
        });

        await db.SaveChangesAsync();
    }

    private static async Task<FinalistBody> Body(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<FinalistBody>(CancellationToken.None))!;

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);

        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync(CancellationToken.None);
            throw new InvalidOperationException($"Login failed for {email}: {response.StatusCode} {content}");
        }

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record Seed(
        Guid First, Guid Second, Guid TemplateId, Guid VacancyId, Guid CandidateId);

    private sealed record ComparisonBody(int FinalistCount, List<ComparisonColumn> Finalists);

    private sealed record ComparisonColumn(
        Guid ApplicationId, Guid? FinalistId, string? FinalistStatus);

    private sealed record PortalRecordBody(PortalFinalistBody? Finalist);

    private sealed record PortalFinalistBody(string Status, string Vacancy);

    private sealed record ChecklistBody(bool Ready, List<CheckBody> Items);

    private sealed record CheckBody(string Key, string Name, bool Ready);

    private sealed record FinalistBody(Guid Id, string Status);

    private sealed record TokenBody(string AccessToken);
}
