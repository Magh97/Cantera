using Cantera.Domain.Common;

namespace Cantera.Application.Pipeline;

/// <summary>PIP-06. One card of the vacancy's pipeline, with the person, the source and the wait.</summary>
public sealed record PipelineCard(
    Guid ApplicationId,
    Guid CandidateId,
    string CandidateName,
    string CandidateEmail,
    int DaysInStage,
    string? ScreeningResult,
    bool NeedsReview,
    Guid SourceChannelId,
    string SourceChannelName,
    bool Overdue,
    int OverdueDays);

/// <summary>PIP-06. One stage column of the pipeline.</summary>
public sealed record PipelineColumn(
    Guid StageId,
    string Key,
    string Name,
    string Kind,
    short Position,
    IReadOnlyList<PipelineCard> Cards);

/// <summary>PIP-06. The vacancy's pipeline and the total it should add up to.</summary>
public sealed record VacancyPipeline(
    Guid VacancyId,
    string VacancyTitle,
    int ActiveCount,
    int OverdueCount,
    IReadOnlyList<PipelineColumn> Stages);

public interface IVacancyPipelineDirectory
{
    Task<VacancyPipeline> ReadAsync(Guid vacancyId, CancellationToken cancellationToken);

    Task<FinalistComparison> FinalistsAsync(Guid vacancyId, CancellationToken cancellationToken);
}

/// <summary>
/// T-069 and PIP-06. The pipeline is a read, never a second source of truth: the cards come from the
/// active applications of the vacancy, grouped by the tenant's stages, and the count is the sum of
/// the cards the API just returned.
/// </summary>
public sealed class VacancyPipelineQueries(IVacancyPipelineDirectory pipelines)
{
    public Task<VacancyPipeline> HandleAsync(Guid vacancyId, CancellationToken cancellationToken) =>
        pipelines.ReadAsync(vacancyId, cancellationToken);

    public Task<FinalistComparison> FinalistsAsync(Guid vacancyId, CancellationToken cancellationToken) =>
        pipelines.FinalistsAsync(vacancyId, cancellationToken);
}
