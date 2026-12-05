using Cantera.Domain.Common;

namespace Cantera.Application.Pipeline;

public sealed record PipelineStageView(
    Guid Id, string Key, string Name, string Kind, short Position, short SlaDays);

public sealed record StagePatch(string? Name, short? Position, short? SlaDays);

public interface IStageDirectory
{
    Task<IReadOnlyList<PipelineStageView>> ListAsync(CancellationToken cancellationToken);

    Task<PipelineStageView> UpdateAsync(Guid id, StagePatch patch, CancellationToken cancellationToken);
}

/// <summary>
/// T-110 and PIP-04. The name, the order and the business-day target are editable; the key and the
/// kind are not, because they are what the transition rules and the seeded data share.
/// </summary>
public sealed class StageHandlers(IStageDirectory stages)
{
    public Task<IReadOnlyList<PipelineStageView>> ListAsync(CancellationToken cancellationToken) =>
        stages.ListAsync(cancellationToken);

    public Task<PipelineStageView> UpdateAsync(Guid id, StagePatch patch, CancellationToken cancellationToken)
    {
        if (patch.Name is not null && string.IsNullOrWhiteSpace(patch.Name))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The stage needs a name.", field: "name");
        }

        if (patch.Position is { } position && position < 1)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The position starts at one.", field: "position");
        }

        if (patch.SlaDays is { } sla && sla is < 1 or > 30)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The SLA is 1 to 30 business days.", field: "slaDays");
        }

        return stages.UpdateAsync(id, patch with { Name = patch.Name?.Trim() }, cancellationToken);
    }
}
