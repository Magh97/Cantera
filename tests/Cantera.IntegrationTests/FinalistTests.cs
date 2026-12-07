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

        var proposed = await admin.PostAsJsonAsync(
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

        var validated = await admin.PostAsJsonAsync(
            $"/api/v1/finalists/{finalist.Id}/validate", new { }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, validated.StatusCode);
        Assert.Equal("validated", (await Body(validated)).Status);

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
            };
            db.Applications.Add(application);
            await db.SaveChangesAsync();
            applications.Add(application.Id);
        }

        await transaction.CommitAsync();

        return new Seed(applications[0], applications[1]);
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

    private sealed record Seed(Guid First, Guid Second);

    private sealed record FinalistBody(Guid Id, string Status);

    private sealed record TokenBody(string AccessToken);
}
