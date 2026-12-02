namespace Cantera.Application.Abstractions;

/// <summary>
/// AUD-01. The one append-only writer. It joins the caller's transaction instead of opening its
/// own: an audit entry for a change that was rolled back is a lie, and a change without its
/// entry is a gap in the evidence. Both or neither.
/// </summary>
public interface IAuditWriter
{
    Task WriteAsync(
        string entity,
        Guid? entityId,
        string action,
        object? before,
        object? after,
        string? reason,
        CancellationToken cancellationToken);
}
