using Cantera.Api.Security;
using Cantera.Application.Audit;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>AUD-02 and AUD-04. The administrator reads the log; the list is newest first.</summary>
public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/audit", async (
                Guid? actorId,
                string? entity,
                Guid? entityId,
                DateTimeOffset? from,
                DateTimeOffset? to,
                int? take,
                int? skip,
                string? cursor,
                AuditHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.QueryAsync(
                    new AuditFilter(
                        actorId, entity, entityId, from, to, take ?? 200, skip ?? 0, CursorQuery.Parse(cursor)),
                    cancellationToken)))
            .WithName("audit.query")
            .WithSummary("Query the audit log with its filters")
            .RequireRoles(RoleKeys.Administrator);

        endpoints.MapGet("/audit/{id:guid}", async (
                Guid id,
                AuditHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.ReadAsync(id, cancellationToken)))
            .WithName("audit.read")
            .WithSummary("One audit entry with its before and after snapshots")
            .RequireRoles(RoleKeys.Administrator);

        return endpoints;
    }
}
