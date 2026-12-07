namespace Cantera.Application.Candidates;

/// <summary>V2-061. One point of the finalist validation checklist.</summary>
public sealed record FinalistCheckItem(string Key, string Name, bool Ready, string? Detail);

public sealed record FinalistChecklistView(
    Guid ApplicationId,
    bool Ready,
    IReadOnlyList<FinalistCheckItem> Items);

/// <summary>
/// V2-061. The nine points that decide whether the offer can be extended. Validation asks this same
/// calculation, so the screen and the decision cannot disagree.
/// </summary>
public interface IFinalistChecklistDirectory
{
    Task<FinalistChecklistView> GetAsync(Guid applicationId, CancellationToken cancellationToken);
}

public sealed class ReadFinalistChecklistHandler(IFinalistChecklistDirectory checklist)
{
    public Task<FinalistChecklistView> HandleAsync(Guid applicationId, CancellationToken cancellationToken) =>
        checklist.GetAsync(applicationId, cancellationToken);
}
