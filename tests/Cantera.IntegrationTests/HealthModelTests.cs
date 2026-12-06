using Cantera.Domain.Candidates;
using Cantera.Domain.Health;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-029. The health model keeps one answer per question and version, one open procedure per rule,
/// and an append-only access log. The unique indexes and the trigger are the authority.
/// </summary>
public sealed class HealthModelTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public HealthModelTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task One_answer_per_question_and_one_open_procedure_per_rule()
    {
        var seed = await SeedAsync("model");

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

            db.HealthAnswers.Add(Answer(seed, "Sí"));
            await db.SaveChangesAsync();

            db.HealthAnswers.Add(Answer(seed, "No"));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

            await transaction.RollbackAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

            var first = Procedure(seed);
            db.HealthProcedures.Add(first);
            await db.SaveChangesAsync();

            var duplicate = Procedure(seed);
            db.HealthProcedures.Add(duplicate);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.Entry(duplicate).State = EntityState.Detached;

            first.Status = HealthProcedureStatus.Attended;
            first.AttendedAt = _fixture.Clock.UtcNow;
            first.AttendedBy = seed.ActorId;
            await db.SaveChangesAsync();

            db.HealthProcedures.Add(Procedure(seed));
            await db.SaveChangesAsync();

            await transaction.RollbackAsync();
        }
    }

    [Fact]
    public async Task The_access_log_is_append_only()
    {
        var seed = await SeedAsync("access");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var log = new HealthAccessLog
        {
            TenantId = _fixture.Login.Id,
            CandidateId = seed.CandidateId,
            ActorId = seed.ActorId,
            Purpose = "Revisión de RH",
            OccurredAt = _fixture.Clock.UtcNow,
        };

        db.HealthAccessLogs.Add(log);
        await db.SaveChangesAsync();

        log.Purpose = "Otra cosa";
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    private async Task<Seed> SeedAsync(string prefix)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var candidate = new Candidate
        {
            TenantId = _fixture.Login.Id,
            LastActivityAt = _fixture.Clock.UtcNow,
        };
        candidate.Register($"Salud {prefix} {Guid.NewGuid():N}"[..20], $"health-{prefix}-{Guid.NewGuid():N}@example.test", null);
        db.Candidates.Add(candidate);

        var actor = await db.UserAccounts.Select(user => user.Id).FirstAsync();
        var questionnaire = new HealthQuestionnaire
        {
            TenantId = _fixture.Login.Id,
            Version = 900 + Random.Shared.Next(1, 900),
            CreatedAt = _fixture.Clock.UtcNow,
        };
        db.HealthQuestionnaires.Add(questionnaire);
        await db.SaveChangesAsync();

        var parent = Question(questionnaire, prefix, "¿Tienes alguna alergia?", HealthQuestionKind.SingleChoice, 1);
        var child = Question(questionnaire, prefix, "¿Cuál alergia?", HealthQuestionKind.Text, 2);
        db.HealthQuestions.AddRange(parent, child);
        await db.SaveChangesAsync();

        var option = new HealthOption
        {
            TenantId = _fixture.Login.Id,
            QuestionId = parent.Id,
            Key = "yes",
            Label = "Sí",
            Position = 1,
        };
        db.HealthOptions.Add(option);
        await db.SaveChangesAsync();

        db.HealthConditions.Add(new HealthCondition
        {
            TenantId = _fixture.Login.Id,
            QuestionId = child.Id,
            ParentQuestionId = parent.Id,
            ParentOptionId = option.Id,
            Effect = HealthConditionEffect.Visible,
            CreatedAt = _fixture.Clock.UtcNow,
        });

        var rule = new HealthRule
        {
            TenantId = _fixture.Login.Id,
            Key = $"allergy-{prefix}-{Guid.NewGuid():N}"[..30],
            Name = "Alergia",
            QuestionId = parent.Id,
            OptionId = option.Id,
            ProcedureKey = "medical_review",
            Priority = HealthProcedurePriority.High,
            CreatedAt = _fixture.Clock.UtcNow,
        };
        db.HealthRules.Add(rule);

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new Seed(
            candidate.Id,
            actor,
            questionnaire.Id,
            parent.Id,
            option.Id,
            rule.Id);
    }

    private static HealthQuestion Question(
        HealthQuestionnaire questionnaire, string prefix, string text, HealthQuestionKind kind, short position) =>
        new()
        {
            TenantId = questionnaire.TenantId,
            QuestionnaireId = questionnaire.Id,
            Key = $"{prefix}-{position}",
            Text = text,
            Kind = kind,
            Position = position,
            Required = true,
            CreatedAt = questionnaire.CreatedAt,
        };

    private HealthAnswer Answer(Seed seed, string text) => new()
    {
        TenantId = _fixture.Login.Id,
        CandidateId = seed.CandidateId,
        QuestionnaireId = seed.QuestionnaireId,
        QuestionId = seed.ParentQuestionId,
        OptionId = seed.OptionId,
        TextValue = text,
        CreatedAt = _fixture.Clock.UtcNow,
        UpdatedAt = _fixture.Clock.UtcNow,
    };

    private HealthProcedure Procedure(Seed seed) => new()
    {
        TenantId = _fixture.Login.Id,
        CandidateId = seed.CandidateId,
        RuleId = seed.RuleId,
        Priority = HealthProcedurePriority.High,
        OpenedAt = _fixture.Clock.UtcNow,
    };

    private sealed record Seed(
        Guid CandidateId,
        Guid ActorId,
        Guid QuestionnaireId,
        Guid ParentQuestionId,
        Guid OptionId,
        Guid RuleId);
}
