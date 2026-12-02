using Cantera.Application.Abstractions;
using Cantera.Domain.Audit;
using Cantera.Infrastructure.Persistence;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Cantera.Infrastructure.Audit;

/// <summary>
/// Writes into the context the request already opened. There is no transaction here on purpose:
/// the entry has to be part of the change it describes, and a writer that commits on its own
/// would leave evidence of changes that never happened.
/// </summary>
public sealed class EfAuditWriter(CanteraDbContext db, IAuditContext context, ICurrentTenant currentTenant) : IAuditWriter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task WriteAsync(
        string entity,
        Guid? entityId,
        string action,
        object? before,
        object? after,
        string? reason,
        CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An audit entry belongs to a tenant; none is bound.");

        var entry = new AuditEntry
        {
            TenantId = tenantId,
            ActorId = context.ActorId,
            ActorRole = context.ActorRole,
            Entity = entity,
            EntityId = entityId,
            Action = action,
            Before = before is null ? null : JsonSerializer.Serialize(before, Json),
            After = after is null ? null : JsonSerializer.Serialize(after, Json),
            Reason = reason,
            Ip = ParseIp(context.IpAddress),
            CorrelationId = ParseCorrelation(context.CorrelationId),
        };

        db.AuditLog.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static IPAddress? ParseIp(string? value) =>
        IPAddress.TryParse(value, out var address) ? address : null;

    /// <summary>
    /// The correlation id is a string in the request and a uuid in the table. A value that is not
    /// a uuid still has to be recorded, so it is hashed into one instead of being dropped.
    /// </summary>
    private static Guid ParseCorrelation(string value)
    {
        if (Guid.TryParse(value, out var parsed))
        {
            return parsed;
        }

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return new Guid(bytes.AsSpan(0, 16));
    }
}

