namespace Cantera.Application.Health;

/// <summary>V2-036. The counters the dashboard shows at the top.</summary>
public sealed record HealthDashboardTotals(
    int Candidates,
    int Submitted,
    int Drafts,
    int Complete,
    int Incomplete,
    int OpenProcedures,
    int AttendedProcedures);

/// <summary>V2-036. One candidate's progress and the state of its procedures.</summary>
public sealed record HealthDashboardCandidateView(
    Guid CandidateId,
    string CandidateName,
    string Status,
    int Answered,
    int Required,
    int Missing,
    bool Complete,
    int OpenProcedures,
    int AttendedProcedures);

/// <summary>V2-036. How many candidates picked one option.</summary>
public sealed record HealthDashboardOptionCount(
    Guid OptionId,
    string Key,
    string Label,
    int Count);

/// <summary>V2-036. One question with how many answered it and the distribution of its options.</summary>
public sealed record HealthDashboardQuestionView(
    Guid QuestionId,
    string Key,
    string Text,
    int Answered,
    IReadOnlyList<HealthDashboardOptionCount> Distribution);

/// <summary>V2-036. One rule and how many procedures it opened or that were attended.</summary>
public sealed record HealthDashboardRuleView(
    Guid RuleId,
    string Key,
    string Name,
    string ProcedureKey,
    string Priority,
    int Open,
    int Attended);

/// <summary>
/// V2-036. One snapshot of the published questionnaire: progress per candidate, the answer
/// distribution per question, the rules and the procedures. The status and rule filters narrow the
/// procedure side, so the counters, the rules and each candidate's procedure counts move together.
/// </summary>
public sealed record HealthDashboardView(
    Guid? QuestionnaireId,
    int? Version,
    HealthDashboardTotals Totals,
    IReadOnlyList<HealthDashboardCandidateView> Candidates,
    IReadOnlyList<HealthDashboardQuestionView> Questions,
    IReadOnlyList<HealthDashboardRuleView> Rules);

public interface IHealthDashboardDirectory
{
    Task<HealthDashboardView> GetAsync(
        string? status,
        Guid? ruleId,
        CancellationToken cancellationToken);
}

public sealed class ReadHealthDashboardHandler(IHealthDashboardDirectory dashboard)
{
    public Task<HealthDashboardView> HandleAsync(
        string? status,
        Guid? ruleId,
        CancellationToken cancellationToken) =>
        dashboard.GetAsync(status, ruleId, cancellationToken);
}
