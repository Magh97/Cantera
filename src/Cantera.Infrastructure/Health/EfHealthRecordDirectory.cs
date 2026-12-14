using Cantera.Application.Abstractions;
using Cantera.Application.Health;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Health;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Health;

/// <summary>
/// V2-033. The candidate's answers against the published version. A draft can be saved repeatedly;
/// submit validates the required visible questions and stamps every row; a submitted record refuses
/// another save until RH reopens it (2.0.3 keeps the read-only state).
/// </summary>
public sealed class EfHealthRecordDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IHealthQuestionnaireDirectory questionnaires,
    IClock clock,
    ISecretProtector protector) : IHealthRecordDirectory
{
    public async Task<PortalHealthView> GetAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        var questionnaire = await questionnaires.GetPublishedAsync(cancellationToken);

        if (questionnaire is null)
        {
            return new PortalHealthView(
                null, null, "none", false, null, false, 0, 0, [], [], []);
        }

        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);
        var answers = await ReadAnswersAsync(candidateId, questionnaire.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Build(questionnaire, answers);
    }

    public async Task<PortalHealthView> SaveAsync(
        Guid candidateId,
        IReadOnlyList<HealthAnswerInput> answers,
        bool submit,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var questionnaire = await questionnaires.GetPublishedAsync(cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.Conflict,
                "The tenant has no published health questionnaire.",
                field: "questionnaireId");

        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == candidateId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.", field: "candidateId");

        if (candidate.AnonymizedAt is not null)
        {
            throw new DomainException(ErrorCodes.Unauthorized, "The health record is not available.");
        }

        if (candidate.Blocked)
        {
            throw new DomainException(ErrorCodes.CandidateBlocked, "The candidate is blocked from contact.");
        }

        var existing = await db.HealthAnswers
            .Where(row => row.CandidateId == candidateId && row.QuestionnaireId == questionnaire.Id)
            .ToListAsync(cancellationToken);

        if (existing.Any(row => row.SubmittedAt is not null))
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "The health questionnaire is already submitted; RH must reopen it.",
                field: "status");
        }

        var questionIds = questionnaire.Questions.Select(question => question.Id).ToHashSet();
        var kept = answers
            .Where(answer => questionIds.Contains(answer.QuestionId))
            .GroupBy(answer => answer.QuestionId)
            .Select(group => group.Last())
            .ToList();

        var resolution = HealthResolver.Resolve(questionnaire, kept);

        if (submit && resolution.MissingRequired.Count > 0)
        {
            var names = questionnaire.Questions
                .Where(question => resolution.MissingRequired.Contains(question.Id))
                .Select(question => question.Text);

            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The health questionnaire is missing: {string.Join("; ", names)}.",
                field: "answers");
        }

        var states = resolution.Questions.ToDictionary(state => state.QuestionId);
        var answerByQuestion = kept.ToDictionary(answer => answer.QuestionId);

        db.HealthAnswers.RemoveRange(existing);

        foreach (var question in questionnaire.Questions)
        {
            if (!states.TryGetValue(question.Id, out var state) || !state.Visible)
            {
                continue;
            }

            answerByQuestion.TryGetValue(question.Id, out var input);

            if (!submit && (input is null || !HealthResolver.IsAnswered(input)))
            {
                continue;
            }

            var text = string.IsNullOrWhiteSpace(input?.TextValue) ? null : input.TextValue.Trim();
            var number = input?.NumberValue;

            db.HealthAnswers.Add(new HealthAnswer
            {
                TenantId = TenantId(),
                CandidateId = candidateId,
                QuestionnaireId = questionnaire.Id,
                QuestionId = question.Id,
                OptionId = input?.OptionId,
                // S-02. Free text is sealed as is; a number travels sealed in text_value because
                // number_value is numeric and cannot hold a ciphertext. The read path decodes both.
                TextValue = text is not null
                    ? ProtectedText.Protect(protector, text)
                    : number is not null
                        ? ProtectedText.ProtectNumber(protector, number.Value)
                        : null,
                NumberValue = text is null && number is not null ? null : number,
                BooleanValue = input?.BooleanValue,
                SubmittedAt = submit ? now : null,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        if (submit)
        {
            await OpenProceduresAsync(candidateId, kept, states, now, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetAsync(candidateId, cancellationToken);
    }

    /// <summary>
    /// V2-034. A submitted answer opens one procedure per active rule that matches it. An open
    /// procedure for the same rule is left alone, so a resubmission does not duplicate the queue.
    /// </summary>
    private async Task OpenProceduresAsync(
        Guid candidateId,
        IReadOnlyList<HealthAnswerInput> answers,
        Dictionary<Guid, HealthQuestionState> states,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var answered = answers
            .Where(answer => answer.OptionId is not null
                && states.TryGetValue(answer.QuestionId, out var state) && state.Visible)
            .GroupBy(answer => answer.QuestionId)
            .ToDictionary(group => group.Key, group => group.Last().OptionId!.Value);

        if (answered.Count == 0)
        {
            return;
        }

        var questionIds = answered.Keys.ToList();
        var rules = await db.HealthRules.AsNoTracking()
            .Where(rule => rule.Active && questionIds.Contains(rule.QuestionId))
            .ToListAsync(cancellationToken);

        var matches = rules
            .Where(rule => answered.TryGetValue(rule.QuestionId, out var option) && option == rule.OptionId)
            .ToList();

        if (matches.Count == 0)
        {
            return;
        }

        var ruleIds = matches.Select(rule => rule.Id).ToList();
        var open = await db.HealthProcedures.AsNoTracking()
            .Where(row => row.CandidateId == candidateId
                && row.Status == HealthProcedureStatus.Open
                && ruleIds.Contains(row.RuleId))
            .Select(row => row.RuleId)
            .ToListAsync(cancellationToken);

        foreach (var rule in matches.Where(rule => !open.Contains(rule.Id)))
        {
            var procedure = new HealthProcedure
            {
                TenantId = TenantId(),
                CandidateId = candidateId,
                RuleId = rule.Id,
                Status = HealthProcedureStatus.Open,
                Priority = rule.Priority,
                OpenedAt = now,
            };

            db.HealthProcedures.Add(procedure);
            db.HealthProcedureLogs.Add(new HealthProcedureLog
            {
                TenantId = TenantId(),
                ProcedureId = procedure.Id,
                ActorId = null,
                Action = "opened",
                Note = "Abierto por el envío del cuestionario de salud.",
                OccurredAt = now,
            });
        }
    }

    private async Task<List<HealthAnswer>> ReadAnswersAsync(
        Guid candidateId, Guid questionnaireId, CancellationToken cancellationToken) =>
        await db.HealthAnswers.AsNoTracking()
            .Where(row => row.CandidateId == candidateId && row.QuestionnaireId == questionnaireId)
            .ToListAsync(cancellationToken);

    private PortalHealthView Build(
        HealthQuestionnaireView questionnaire,
        IReadOnlyList<HealthAnswer> answers)
    {
        var decoded = answers.ToDictionary(
            answer => answer.QuestionId,
            answer =>
            {
                var (text, number) = ProtectedText.DecodeAnswer(protector, answer.TextValue, answer.NumberValue);
                return new HealthAnswerView(
                    answer.QuestionId, answer.OptionId, text, number, answer.BooleanValue);
            });

        var inputs = decoded.Values
            .Select(answer => new HealthAnswerInput(
                answer.QuestionId,
                answer.OptionId,
                answer.TextValue,
                answer.NumberValue,
                answer.BooleanValue))
            .ToList();

        var resolution = HealthResolver.Resolve(questionnaire, inputs);
        var states = resolution.Questions.ToDictionary(state => state.QuestionId);

        var questions = questionnaire.Questions
            .Select(question =>
            {
                var state = states.GetValueOrDefault(question.Id);

                return new PortalHealthQuestionView(
                    question,
                    decoded.GetValueOrDefault(question.Id),
                    state?.Visible ?? true,
                    state?.Required ?? question.Required);
            })
            .ToList();

        var submittedAt = answers
            .Where(answer => answer.SubmittedAt is not null)
            .Select(answer => answer.SubmittedAt)
            .Max();

        var submitted = submittedAt is not null;

        return new PortalHealthView(
            questionnaire.Id,
            questionnaire.Version,
            questionnaire.Status,
            submitted,
            submittedAt,
            submitted && resolution.MissingRequired.Count == 0,
            states.Values.Count(state => state.Answered),
            states.Values.Count(state => state.Visible && state.Required),
            resolution.MissingRequired,
            questionnaire.Conditions,
            questions);
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A health record is written inside a tenant; none is bound.");
}
