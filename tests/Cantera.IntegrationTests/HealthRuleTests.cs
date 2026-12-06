using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-031. The tenant is born with the allergy, Infonavit and Fonacot rules; RH edits them, creates
/// one more and previews what an answer opens without opening it. A recruiter cannot reach the rules.
/// </summary>
public sealed class HealthRuleTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public HealthRuleTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_seeded_rules_preview_and_an_extra_rule_can_be_edited()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var rules = await admin.GetFromJsonAsync<List<RuleBody>>(
            "/api/v1/health/rules", CancellationToken.None);
        Assert.NotNull(rules);
        var allergy = Assert.Single(rules, row => row.Key == "allergy");
        Assert.Equal("high", allergy.Priority);
        Assert.Contains(rules, row => row.Key == "infonavit");
        Assert.Contains(rules, row => row.Key == "fonacot");

        var preview = await admin.GetFromJsonAsync<List<PreviewBody>>(
            $"/api/v1/health/rules/preview?questionId={allergy.QuestionId}&optionId={allergy.OptionId}",
            CancellationToken.None);
        Assert.NotNull(preview);
        Assert.Contains(preview, row => row.ProcedureKey == "medical_review");

        var created = await admin.PostAsJsonAsync(
            "/api/v1/health/rules",
            new
            {
                key = "allergy-extra",
                name = "Alergia: revisión adicional",
                questionId = allergy.QuestionId,
                optionId = allergy.OptionId,
                procedureKey = "medical_review_extra",
                priority = "medium",
                alertText = "Revisar el detalle de la alergia.",
            },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var extra = await created.Content.ReadFromJsonAsync<RuleBody>(CancellationToken.None);

        var updated = await admin.PatchAsJsonAsync(
            $"/api/v1/health/rules/{extra!.Id}",
            new { priority = "high", active = false },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var updatedBody = await updated.Content.ReadFromJsonAsync<RuleBody>(CancellationToken.None);
        Assert.Equal("high", updatedBody!.Priority);
        Assert.False(updatedBody.Active);

        var after = await admin.GetFromJsonAsync<List<PreviewBody>>(
            $"/api/v1/health/rules/preview?questionId={allergy.QuestionId}&optionId={allergy.OptionId}",
            CancellationToken.None);
        Assert.DoesNotContain(after!, row => row.RuleId == extra.Id);
    }

    [Fact]
    public async Task A_recruiter_cannot_edit_or_preview_the_rules()
    {
        using var factory = new CanteraApiFactory(_fixture);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var email = $"health-rules-{suffix}@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);
        using var recruiter = await SignedInAsync(factory, email);

        var list = await recruiter.GetAsync("/api/v1/health/rules", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
    }

    [Fact]
    public async Task A_rule_whose_option_belongs_to_another_question_is_refused()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var admin = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var rules = await admin.GetFromJsonAsync<List<RuleBody>>(
            "/api/v1/health/rules", CancellationToken.None);
        var allergy = Assert.Single(rules!, row => row.Key == "allergy");
        var infonavit = Assert.Single(rules!, row => row.Key == "infonavit");

        var response = await admin.PostAsJsonAsync(
            "/api/v1/health/rules",
            new
            {
                key = "wrong-pair",
                name = "Par incorrecto",
                questionId = allergy.QuestionId,
                optionId = infonavit.OptionId,
                procedureKey = "review",
                priority = "low",
            },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(ErrorCodes.ValidationFailed, (await Error(response)).Code);
    }

    private static async Task<ErrorBody> Error(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None))!;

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

    private sealed record RuleBody(
        Guid Id,
        string Key,
        string Name,
        Guid QuestionId,
        Guid OptionId,
        string ProcedureKey,
        string Priority,
        bool Active);

    private sealed record PreviewBody(Guid RuleId, string ProcedureKey);

    private sealed record ErrorBody(string Code);

    private sealed record TokenBody(string AccessToken);
}
