namespace Cantera.Application.Pipeline;

/// <summary>ITV-07. One finalist column: screening, weighted score, days in stage, source and interviews.</summary>
public sealed record FinalistColumn(
    Guid ApplicationId,
    Guid CandidateId,
    string CandidateName,
    string CandidateEmail,
    string? ScreeningResult,
    decimal? WeightedScore,
    int DaysInStage,
    Guid SourceChannelId,
    string SourceChannelName,
    int InterviewCount,
    bool NeedsReview);

public sealed record FinalistComparison(
    Guid VacancyId,
    string VacancyTitle,
    int FinalistCount,
    IReadOnlyList<FinalistColumn> Finalists);
