using Cantera.Application.Abstractions;
using Cantera.Application.Health;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Health;
using Cantera.Infrastructure.Persistence;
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
    IClock clock) : IHealthRecordDirectory
{
    public async Task<PortalHealthView> GetAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        var questionnaire = await questionnaires.GetPublishedAsync(cancellationToken);

        if (questionnaire is null)
        {
            return new PortalHealthView(
                null, null, "none", false, null, false, 0, 0, [], []);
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

            db.HealthAnswers.Add(new HealthAnswer
            {
                TenantId = TenantId(),
                CandidateId = candidateId,
                QuestionnaireId = questionnaire.Id,
                QuestionId = question.Id,
                OptionId = input?.OptionId,
                TextValue = string.IsNullOrWhiteSpace(input?.TextValue) ? null : input.TextValue.Trim(),
                NumberValue = input?.NumberValue,
                BooleanValue = input?.BooleanValue,
                SubmittedAt = submit ? now : null,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetAsync(candidateId, cancellationToken);
    }

    private async Task<List<HealthAnswer>> ReadAnswersAsync(
        Guid candidateId, Guid questionnaireId, CancellationToken cancellationToken) =>
        await db.HealthAnswers.AsNoTracking()
            .Where(row => row.CandidateId == candidateId && row.QuestionnaireId == questionnaireId)
            .ToListAsync(cancellationToken);

    private static PortalHealthView Build(
        HealthQuestionnaireView questionnaire,
        IReadOnlyList<HealthAnswer> answers)
    {
        var inputs = answers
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
                var answer = answers.SingleOrDefault(row => row.QuestionId == question.Id);
                var state = states.GetValueOrDefault(question.Id);

                return new PortalHealthQuestionView(
                    question,
                    answer is null
                        ? null
                        : new HealthAnswerView(
                            answer.QuestionId,
                            answer.OptionId,
                            answer.TextValue,
                            answer.NumberValue,
                            answer.BooleanValue),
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
            questions);
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A health record is written inside a tenant; none is bound.");
}
