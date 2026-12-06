namespace Cantera.Application.Abstractions;

/// <summary>
/// V2-010. The analytical timeline writer. It joins the caller's transaction for the same reason
/// the audit writer does: an event for a change that rolled back is a lie. Audit and process event
/// describe the same instant from two angles, and both are committed or neither is.
/// </summary>
public interface IProcessEventWriter
{
    Task WriteAsync(
        string entity,
        Guid entityId,
        string action,
        Guid? organizationId,
        object? data,
        CancellationToken cancellationToken);
}
