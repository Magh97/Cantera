using Cantera.Domain.Common;

namespace Cantera.Application.Audit;

public sealed record AuditEntryView(
    Guid Id,
    Guid? ActorId,
    string? ActorRole,
    string Entity,
    Guid? EntityId,
    string Action,
    string? Reason,
    Guid CorrelationId,
    DateTimeOffset OccurredAt);

public sealed record AuditDetailView(
    Guid Id,
    Guid? ActorId,
    string? ActorRole,
    string Entity,
    Guid? EntityId,
    string Action,
    string? Before,
    string? After,
    string? Reason,
    string? IpAddress,
    Guid CorrelationId,
    DateTimeOffset OccurredAt);

public sealed record AuditFilter(
    Guid? ActorId,
    string? Entity,
    Guid? EntityId,
    DateTimeOffset? From,
    DateTimeOffset? To,
    int Take,
    int Skip = 0,
    Guid? Cursor = null);

public interface IAuditDirectory
{
    Task<IReadOnlyList<AuditEntryView>> QueryAsync(AuditFilter filter, CancellationToken cancellationToken);

    Task<AuditDetailView> ReadAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>
/// T-116, AUD-02 and AUD-04. The list is newest first and capped; a start after the end is a field
/// error. The detail is the only place the before and after snapshots travel.
/// </summary>
public sealed class AuditHandlers(IAuditDirectory entries)
{
    public Task<IReadOnlyList<AuditEntryView>> QueryAsync(AuditFilter filter, CancellationToken cancellationToken)
    {
        if (filter.From is { } from && filter.To is { } to && from > to)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The start is before the end.", field: "from");
        }

        if (filter.Take is < 1 or > 500)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The page is 1 to 500 entries.", field: "take");
        }

        if (filter.Skip < 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The offset cannot be negative.", field: "skip");
        }

        if (filter.Cursor is not null && filter.Skip > 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "Use either cursor or skip, not both.", field: "cursor");
        }

        return entries.QueryAsync(
            filter with { Entity = string.IsNullOrWhiteSpace(filter.Entity) ? null : filter.Entity.Trim() },
            cancellationToken);
    }

    public Task<AuditDetailView> ReadAsync(Guid id, CancellationToken cancellationToken) =>
        entries.ReadAsync(id, cancellationToken);
}
