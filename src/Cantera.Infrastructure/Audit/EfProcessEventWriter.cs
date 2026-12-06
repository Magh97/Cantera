using System.Security.Cryptography;
using System.Text;
using Cantera.Application.Abstractions;
using Cantera.Domain.Audit;
using Cantera.Infrastructure.Persistence;

namespace Cantera.Infrastructure.Audit;

/// <summary>
/// V2-010. Writes into the context the caller already opened, so the event and the change it
/// describes share one commit. The actor, the role and the correlation id come from the request;
/// the instant comes from the injected clock, so a test can place events without waiting.
/// </summary>
public sealed class EfProcessEventWriter(
    CanteraDbContext db,
    IAuditContext context,
    ICurrentTenant currentTenant,
    IClock clock) : IProcessEventWriter
{
    public async Task WriteAsync(
        string entity,
        Guid entityId,
        string action,
        Guid? organizationId,
        object? data,
        CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A process event belongs to a tenant; none is bound.");

        db.ProcessEvents.Add(ProcessEvent.Create(
            tenantId,
            organizationId,
            entity,
            entityId,
            action,
            context.ActorId,
            context.ActorRole,
            data,
            ParseCorrelation(context.CorrelationId),
            clock.UtcNow));

        await db.SaveChangesAsync(cancellationToken);
    }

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
