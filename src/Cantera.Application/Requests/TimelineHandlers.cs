using System.Text.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Org;
using Cantera.Application.Org.Organizations;
using Cantera.Domain.Common;

namespace Cantera.Application.Requests;

/// <summary>
/// V2-010. One row of the request timeline: the normalized event, the actor who caused it and the
/// facts that explain it. The audit entry stays the evidence; this view is what a screen reads.
/// </summary>
public sealed record TimelineEntry(
    Guid Id,
    string Entity,
    Guid EntityId,
    Guid? OrganizationId,
    string Action,
    Guid? ActorId,
    string? ActorName,
    string? ActorEmail,
    string? ActorRole,
    DateTimeOffset OccurredAt,
    JsonElement? Data);

public interface IProcessEventDirectory
{
    Task<IReadOnlyList<TimelineEntry>> ReadAsync(
        string entity, Guid entityId, CancellationToken cancellationToken);
}

/// <summary>
/// V2-010. The timeline of one request. It is scoped like the request it belongs to: an account
/// outside the organization of the request gets the same 404 as the request detail, never a
/// different answer that would reveal the row exists.
/// </summary>
public sealed class RequestTimelineHandler(
    IProcessEventDirectory events,
    IRequestDirectory requests,
    IUnitDirectory units,
    OrganizationScopeContext visible)
{
    public async Task<IReadOnlyList<TimelineEntry>> HandleAsync(
        Guid requestId, CancellationToken cancellationToken)
    {
        var request = await requests.FindAsync(requestId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The request does not exist.");

        var allowed = await visible.AllowedAsync(cancellationToken);

        if (allowed is not null)
        {
            var unit = await units.FindAsync(request.UnitId, cancellationToken);

            if (unit?.OrganizationId is not { } organizationId || !allowed.Contains(organizationId))
            {
                throw new DomainException(ErrorCodes.NotFound, "The request does not exist.");
            }
        }

        return await events.ReadAsync("request", requestId, cancellationToken);
    }
}
