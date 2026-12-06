using System.Text.Json;

namespace Cantera.Domain.Audit;

/// <summary>
/// V2-010. One row of the normalized timeline that feeds the metrics. The immutable audit entry
/// remains the compliance record; this stream answers "who did what, when and why" for a request,
/// an application or an organization without replaying the audit payloads. Append-only, like the
/// audit log: a correction is a new event.
/// </summary>
public sealed class ProcessEvent
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid? OrganizationId { get; set; }

    /// <summary>The kind of row the event describes: request, application, organization.</summary>
    public string Entity { get; set; } = string.Empty;

    public Guid EntityId { get; set; }

    /// <summary>The verb of the timeline: assigned, reassigned, imported.</summary>
    public string Action { get; set; } = string.Empty;

    public Guid? ActorId { get; set; }

    public string? ActorRole { get; set; }

    /// <summary>The event's own facts as JSON: recruiter, reason, counts. Never a second copy of the row.</summary>
    public string? Data { get; set; }

    public Guid CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; private set; } = DateTimeOffset.UtcNow;

    public static ProcessEvent Create(
        Guid tenantId,
        Guid? organizationId,
        string entity,
        Guid entityId,
        string action,
        Guid? actorId,
        string? actorRole,
        object? data,
        Guid correlationId,
        DateTimeOffset occurredAt)
    {
        return new ProcessEvent
        {
            TenantId = tenantId,
            OrganizationId = organizationId,
            Entity = entity,
            EntityId = entityId,
            Action = action,
            ActorId = actorId,
            ActorRole = actorRole,
            Data = data is null ? null : JsonSerializer.Serialize(data, JsonOptions),
            CorrelationId = correlationId,
            OccurredAt = occurredAt,
        };
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
}
