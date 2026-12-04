using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Cantera.Domain.Candidates;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-058 and CAN-09. Candidates live outside the authentication system: their address cannot sign
/// in, and a token whose subject is a candidate is not an actor. The guard resolves a session from
/// <c>user_account</c> and nowhere else, which is what this file proves from the outside.
/// </summary>
public sealed class CandidateAuthenticationTests : IClassFixture<PostgresFixture>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly PostgresFixture _fixture;

    public CandidateAuthenticationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_candidate_address_cannot_sign_in()
    {
        var email = await CandidateAsync();

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password = "Cantera.2026!" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var error = await response.Content.ReadFromJsonAsync<ErrorBody>(Json, CancellationToken.None);
        Assert.Equal("INVALID_CREDENTIALS", error!.Code);
    }

    [Fact]
    public async Task A_token_whose_subject_is_a_candidate_cannot_act()
    {
        var candidateId = await CandidateIdAsync();

        using var factory = new CanteraApiFactory(_fixture);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", TokenFor(candidateId, _fixture.Login.Id));

        var response = await client.GetAsync("/api/v1/candidates", CancellationToken.None);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<string> CandidateAsync() => await EmailAsync(await CandidateIdAsync());

    private async Task<Guid> CandidateIdAsync()
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register("Candidato Sin Cuenta", $"sin-cuenta-{Guid.NewGuid():N}@example.test", phone: null);

        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return candidate.Id;
    }

    private async Task<string> EmailAsync(Guid candidateId)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        var email = await db.Candidates.AsNoTracking()
            .Where(candidate => candidate.Id == candidateId)
            .Select(candidate => candidate.Email)
            .SingleAsync();
        await transaction.CommitAsync();
        return email;
    }

    /// <summary>
    /// A token signed exactly as the API signs its own, with a candidate id as its subject. The
    /// signature is valid; the session is not, because no user account carries that id.
    /// </summary>
    private static string TokenFor(Guid subject, Guid tenantId)
    {
        var now = DateTime.UtcNow;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = "cantera",
            Audience = "cantera-api",
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddHours(1),
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", subject.ToString("D")),
                new Claim("tenant_id", tenantId.ToString("D")),
            ]),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(PostgresFixture.SigningKey)),
                SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
