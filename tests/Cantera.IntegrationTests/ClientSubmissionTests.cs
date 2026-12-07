using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-111. The agency sends a candidate to one client; a second active send fails, only the client
/// answers, a rejection needs its reason and the agency can withdraw before the answer.
/// </summary>
public sealed class ClientSubmissionTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public ClientSubmissionTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_submission_is_sent_answered_and_withdrawn_by_the_right_side()
    {
        var seed = await SeedAsync();
        var recruiterEmail = $"sub-recruiter-{Guid.NewGuid().ToString("N")[..6]}@login.test";
        await _fixture.CreateUserAsync(recruiterEmail, Password, RoleKeys.Recruiter);

        using var factory = new CanteraApiFactory(_fixture);
        using var recruiter = await SignedInAsync(factory, recruiterEmail);
        using var client = await SignedInAsync(factory, seed.ClientEmail);

        var sent = await recruiter.PostAsJsonAsync(
            $"/api/v1/applications/{seed.ApplicationId}/client-submissions",
            new { organizationId = seed.OrganizationId },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        var submission = await sent.Content.ReadFromJsonAsync<SubmissionBody>(CancellationToken.None);
        Assert.Equal("sent", submission!.Status);

        var again = await recruiter.PostAsJsonAsync(
            $"/api/v1/applications/{seed.ApplicationId}/client-submissions",
            new { organizationId = seed.OrganizationId },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var recruiterAccepts = await recruiter.PostAsJsonAsync(
            $"/api/v1/client-submissions/{submission.Id}/accept", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, recruiterAccepts.StatusCode);

        var accepted = await client.PostAsJsonAsync(
            $"/api/v1/client-submissions/{submission.Id}/accept", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("accepted", (await Body(accepted)).Status);

        var withdrawAccepted = await recruiter.PostAsJsonAsync(
            $"/api/v1/client-submissions/{submission.Id}/withdraw", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Conflict, withdrawAccepted.StatusCode);

        var second = await recruiter.PostAsJsonAsync(
            $"/api/v1/applications/{seed.ApplicationId}/client-submissions",
            new { organizationId = seed.OrganizationId },
            CancellationToken.None);
        var pending = await second.Content.ReadFromJsonAsync<SubmissionBody>(CancellationToken.None);

        var shortReason = await client.PostAsJsonAsync(
            $"/api/v1/client-submissions/{pending!.Id}/reject", new { reason = "corto" }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, shortReason.StatusCode);

        var rejected = await client.PostAsJsonAsync(
            $"/api/v1/client-submissions/{pending.Id}/reject",
            new { reason = "El perfil no cubre la vacante." },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.Equal("rejected", (await Body(rejected)).Status);

        var inbox = await client.GetFromJsonAsync<List<InboxBody>>(
            $"/api/v1/client-submissions?organizationId={seed.OrganizationId}", CancellationToken.None);
        Assert.Equal(2, inbox!.Count);
        Assert.Contains(inbox, row => row.Status == "rejected" && row.CandidateName.StartsWith("Envío", StringComparison.Ordinal));

        var foreign = await client.GetAsync(
            $"/api/v1/client-submissions?organizationId={Guid.NewGuid()}", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);

        Guid placementId;

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            var application = await db.Applications.SingleAsync(row => row.Id == seed.ApplicationId);
            var placement = new Domain.Clients.Placement
            {
                TenantId = _fixture.Login.Id,
                ApplicationId = seed.ApplicationId,
                SubmissionId = pending.Id,
                OrganizationId = seed.OrganizationId,
                CandidateId = application.CandidateId,
                VacancyId = application.VacancyId,
                StartDate = DateOnly.FromDateTime(_fixture.Clock.UtcNow.UtcDateTime),
                SalaryMonthly = 30000m,
                FeePercentage = 15m,
                FeeAmount = 4500m,
                CreatedAt = _fixture.Clock.UtcNow,
            };
            db.Placements.Add(placement);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            placementId = placement.Id;
        }

        var placements = await client.GetFromJsonAsync<List<PlacementBody>>(
            $"/api/v1/placements?organizationId={seed.OrganizationId}", CancellationToken.None);
        Assert.Contains(placements!, row => row.Id == placementId && row.FeeAmount == 4500m);

        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);
        var paid = await admin.PatchAsJsonAsync(
            $"/api/v1/placements/{placementId}/fee", new { status = "paid" }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);
        Assert.Equal("paid", (await paid.Content.ReadFromJsonAsync<PlacementBody>(CancellationToken.None))!.FeeStatus);

        var profile = await admin.PutAsJsonAsync(
            $"/api/v1/organizations/{seed.OrganizationId}/client-profile",
            new { feePercentage = 20m },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
        var saved = await profile.Content.ReadFromJsonAsync<ProfileBody>(CancellationToken.None);
        Assert.Equal(20m, saved!.FeePercentage);

        var clientEmail2 = $"client-account-{Guid.NewGuid().ToString("N")[..6]}@login.test";
        var created = await admin.PostAsJsonAsync(
            $"/api/v1/organizations/{seed.OrganizationId}/client-users",
            new { email = clientEmail2, fullName = "Contacto Cliente", password = "Cantera.2026!" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);

        using var newClient = await SignedInAsync(factory, clientEmail2);
        var me = await newClient.GetFromJsonAsync<MeBody>("/api/v1/auth/me", CancellationToken.None);
        Assert.Contains("client", me!.Roles);

        var report = await admin.GetFromJsonAsync<List<ReportBody>>(
            "/api/v1/reports/clients", CancellationToken.None);
        Assert.Contains(report!, row => row.OrganizationId == seed.OrganizationId && row.Sent == 2);

        var export = await admin.GetAsync("/api/v1/reports/clients/export", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
    }

    private async Task<Seed> SeedAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var clientEmail = $"sub-client-{suffix}@login.test";

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var stage = await db.PipelineStages.OrderBy(row => row.Position).FirstAsync();
        var channel = await db.PublicationChannels.OrderBy(row => row.Key).FirstAsync();
        var admin = await db.UserAccounts.SingleAsync(row => row.Email == PostgresFixture.LoginEmail);

        var organization = new Organization
        {
            TenantId = _fixture.Login.Id,
            Code = $"SU-{suffix}",
            Name = $"Cliente envío {suffix}",
            LegalName = $"Cliente envío {suffix}, S.A. de C.V.",
            Kind = OrganizationKinds.Client,
        };
        db.Organizations.Add(organization);
        await db.SaveChangesAsync();

        var unit = new OrgUnit
        {
            TenantId = _fixture.Login.Id,
            OrganizationId = organization.Id,
            Code = $"SU-{suffix}-U",
            Name = $"Unidad {suffix}",
        };
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync();

        var position = new Position
        {
            TenantId = _fixture.Login.Id,
            UnitId = unit.Id,
            Code = $"SU-{suffix}-P",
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
        await db.SaveChangesAsync();

        var request = new HeadcountRequest
        {
            TenantId = _fixture.Login.Id,
            Kind = RequestKind.New,
            UnitId = unit.Id,
            TemplateId = template.Id,
            PositionId = position.Id,
            Headcount = 1,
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
            Openings = 1,
        };
        db.Vacancies.Add(vacancy);
        await db.SaveChangesAsync();

        var candidate = new Candidate { TenantId = _fixture.Login.Id, LastActivityAt = _fixture.Clock.UtcNow };
        candidate.Register($"Envío {suffix}", $"sub-{suffix}@example.test", phone: null);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var application = new CandidateApplication
        {
            TenantId = _fixture.Login.Id,
            VacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            CurrentStageId = stage.Id,
            SourceChannelId = channel.Id,
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();

        var role = await db.Roles.SingleAsync(row => row.Key == RoleKeys.Client);
        await transaction.CommitAsync();

        var clientUser = await _fixture.CreateUserAsync(clientEmail, Password, RoleKeys.Client);

        await using var membershipDb = _fixture.CreateContext();
        await using var membershipTransaction = await membershipDb.BeginTenantTransactionAsync(_fixture.Login.Id);
        membershipDb.OrganizationMemberships.Add(new OrganizationMembership
        {
            TenantId = _fixture.Login.Id,
            OrganizationId = organization.Id,
            UserId = clientUser.Id,
            RoleId = role.Id,
            CreatedAt = _fixture.Clock.UtcNow,
        });
        await membershipDb.SaveChangesAsync();
        await membershipTransaction.CommitAsync();

        return new Seed(application.Id, organization.Id, clientEmail);
    }

    private static async Task<SubmissionBody> Body(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<SubmissionBody>(CancellationToken.None))!;

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record Seed(Guid ApplicationId, Guid OrganizationId, string ClientEmail);

    private sealed record SubmissionBody(Guid Id, string Status);

    private sealed record InboxBody(Guid Id, string Status, string CandidateName);

    private sealed record PlacementBody(Guid Id, decimal FeeAmount, string FeeStatus);

    private sealed record ProfileBody(decimal FeePercentage);

    private sealed record ReportBody(Guid OrganizationId, int Sent);

    private sealed record MeBody(Guid Id, List<string> Roles);

    private sealed record TokenBody(string AccessToken);
}
