using Cantera.Application.Abstractions;
using Cantera.Application.Health;
using Cantera.Domain.Common;
using Cantera.Domain.Health;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Health;

/// <summary>
/// V2-036. One snapshot of the published questionnaire inside one tenant transaction: the progress
/// per candidate from the resolver, the distribution per question from the answers, and the rules
/// with the procedures the filters left. The dashboard cannot disagree with the record because both
/// read the same answers and the same resolver.
/// </summary>
public sealed class EfHealthDashboardDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : IHealthDashboardDirectory
{
    public async Task<HealthDashboardView> GetAsync(
        string? status,
        Guid? ruleId,
        CancellationToken cancellationToken)
    {
        var procedureFilter = ParseStatus(status);

        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var questionnaire = await db.HealthQuestionnaires.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Status == HealthQuestionnaireStatus.Published, cancellationToken);

        if (questionnaire is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return Empty();
        }

        var view = await ReadQuestionnaireAsync(questionnaire, cancellationToken);

        var answers = await db.HealthAnswers.AsNoTracking()
            .Where(row => row.QuestionnaireId == questionnaire.Id)
            .ToListAsync(cancellationToken);

        var progress = answers
            .GroupBy(row => row.CandidateId)
            .Select(group => Progress(view, group.Key, group.ToList()))
            .ToList();

        var candidateIds = progress.Select(row => row.CandidateId).ToList();

        var candidateNames = await db.Candidates.AsNoTracking()
            .Where(candidate => candidateIds.Contains(candidate.Id))
            .ToDictionaryAsync(candidate => candidate.Id, candidate => candidate.FullName, cancellationToken);

        var proceduresQuery = db.HealthProcedures.AsNoTracking()
            .Where(row => candidateIds.Contains(row.CandidateId));

        if (procedureFilter is { } wanted)
        {
            proceduresQuery = proceduresQuery.Where(row => row.Status == wanted);
        }

        if (ruleId is { } rule)
        {
            proceduresQuery = proceduresQuery.Where(row => row.RuleId == rule);
        }

        var procedures = await proceduresQuery.ToListAsync(cancellationToken);

        var rulesQuery = db.HealthRules.AsNoTracking();

        if (ruleId is { } only)
        {
            rulesQuery = rulesQuery.Where(row => row.Id == only);
        }

        var rules = await rulesQuery.OrderBy(row => row.Name).ToListAsync(cancellationToken);

        var optionsByQuestion = view.Questions
            .ToDictionary(question => question.Id, question => question.Options);

        var candidates = progress
            .Select(row =>
            {
                var mine = procedures.Where(procedure => procedure.CandidateId == row.CandidateId).ToList();

                return new HealthDashboardCandidateView(
                    row.CandidateId,
                    candidateNames.GetValueOrDefault(row.CandidateId, string.Empty),
                    row.Status,
                    row.Answered,
                    row.Required,
                    row.Missing,
                    row.Complete,
                    mine.Count(procedure => procedure.Status == HealthProcedureStatus.Open),
                    mine.Count(procedure => procedure.Status == HealthProcedureStatus.Attended));
            })
            .OrderByDescending(row => row.Status == "submitted")
            .ThenBy(row => row.CandidateName)
            .ToList();

        var questions = view.Questions
            .Select(question => new HealthDashboardQuestionView(
                question.Id,
                question.Key,
                question.Text,
                answers.Count(answer => answer.QuestionId == question.Id && IsAnswered(answer)),
                optionsByQuestion.GetValueOrDefault(question.Id, [])
                    .Select(option => new HealthDashboardOptionCount(
                        option.Id,
                        option.Key,
                        option.Label,
                        answers.Count(answer => answer.QuestionId == question.Id && answer.OptionId == option.Id)))
                    .ToList()))
            .ToList();

        var ruleViews = rules
            .Select(rule =>
            {
                var mine = procedures.Where(procedure => procedure.RuleId == rule.Id).ToList();

                return new HealthDashboardRuleView(
                    rule.Id,
                    rule.Key,
                    rule.Name,
                    rule.ProcedureKey,
                    HealthWords.Priority(rule.Priority),
                    mine.Count(procedure => procedure.Status == HealthProcedureStatus.Open),
                    mine.Count(procedure => procedure.Status == HealthProcedureStatus.Attended));
            })
            .ToList();

        var totals = new HealthDashboardTotals(
            candidates.Count,
            candidates.Count(row => row.Status == "submitted"),
            candidates.Count(row => row.Status == "draft"),
            candidates.Count(row => row.Complete),
            candidates.Count(row => row.Status == "submitted" && !row.Complete),
            procedures.Count(procedure => procedure.Status == HealthProcedureStatus.Open),
            procedures.Count(procedure => procedure.Status == HealthProcedureStatus.Attended));

        await transaction.CommitAsync(cancellationToken);

        return new HealthDashboardView(
            questionnaire.Id,
            questionnaire.Version,
            totals,
            candidates,
            questions,
            ruleViews);
    }

    private async Task<HealthQuestionnaireView> ReadQuestionnaireAsync(
        HealthQuestionnaire questionnaire, CancellationToken cancellationToken)
    {
        var questions = await db.HealthQuestions.AsNoTracking()
            .Where(row => row.QuestionnaireId == questionnaire.Id)
            .OrderBy(row => row.Position)
            .ThenBy(row => row.Key)
            .ToListAsync(cancellationToken);

        var questionIds = questions.Select(row => row.Id).ToList();

        var options = await db.HealthOptions.AsNoTracking()
            .Where(row => questionIds.Contains(row.QuestionId))
            .OrderBy(row => row.Position)
            .ToListAsync(cancellationToken);

        var optionsByQuestion = options
            .GroupBy(row => row.QuestionId)
            .ToDictionary(group => group.Key, group => group.ToList());

        var conditions = await db.HealthConditions.AsNoTracking()
            .Where(row => questionIds.Contains(row.QuestionId))
            .ToListAsync(cancellationToken);

        return new HealthQuestionnaireView(
            questionnaire.Id,
            questionnaire.Version,
            HealthWords.Questionnaire(questionnaire.Status),
            questionnaire.PublishedAt,
            questions.Select(question => new HealthQuestionView(
                question.Id,
                question.Key,
                question.Text,
                question.HelpText,
                HealthWords.Question(question.Kind),
                question.Position,
                question.Required,
                question.Active,
                optionsByQuestion.GetValueOrDefault(question.Id, [])
                    .Select(option => new HealthOptionView(
                        option.Id, option.Key, option.Label, option.Position, option.Active))
                    .ToList())).ToList(),
            conditions.Select(condition => new HealthConditionView(
                condition.Id,
                condition.QuestionId,
                condition.ParentQuestionId,
                condition.ParentOptionId,
                HealthWords.Condition(condition.Effect))).ToList());
    }

    private static ProgressRow Progress(
        HealthQuestionnaireView questionnaire, Guid candidateId, List<HealthAnswer> answers)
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
        var submitted = answers.Exists(answer => answer.SubmittedAt is not null);

        return new ProgressRow(
            candidateId,
            submitted ? "submitted" : "draft",
            resolution.Questions.Count(state => state.Answered),
            resolution.Questions.Count(state => state.Visible && state.Required),
            resolution.MissingRequired.Count,
            submitted && resolution.MissingRequired.Count == 0);
    }

    private static bool IsAnswered(HealthAnswer answer) =>
        answer.OptionId is not null
        || !string.IsNullOrWhiteSpace(answer.TextValue)
        || answer.NumberValue is not null
        || answer.BooleanValue is not null;

    private static HealthProcedureStatus? ParseStatus(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim() switch
        {
            "open" => HealthProcedureStatus.Open,
            "attended" => HealthProcedureStatus.Attended,
            _ => throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The status is open or attended.",
                field: "status"),
        };
    }

    private static HealthDashboardView Empty() => new(
        null,
        null,
        new HealthDashboardTotals(0, 0, 0, 0, 0, 0, 0),
        [],
        [],
        []);

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("The health dashboard reads inside a tenant; none is bound.");

    private sealed record ProgressRow(
        Guid CandidateId,
        string Status,
        int Answered,
        int Required,
        int Missing,
        bool Complete);
}
