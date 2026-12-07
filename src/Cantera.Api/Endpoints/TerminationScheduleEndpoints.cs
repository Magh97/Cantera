using System.Globalization;
using Cantera.Api.Security;
using Cantera.Application.Requests;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>V2-078 and V2-079. Cancel or move an approved departure before its day.</summary>
public static class TerminationScheduleEndpoints
{
    private sealed record CancelRequest(string? Reason);

    private sealed record RescheduleRequest(string? Date, string? Reason);

    public static IEndpointRouteBuilder MapTerminationScheduleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/requests/{id:guid}/termination/cancel", async (
                Guid id,
                CancelRequest request,
                CurrentSession session,
                TerminationScheduleHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.CancelAsync(
                    id, request.Reason, session.Require().Id, cancellationToken)))
            .WithName("requests.termination.cancel")
            .WithSummary("Cancel an approved departure dated ahead")
            .RequireRoles(RoleKeys.Direction, RoleKeys.RhManager, RoleKeys.Administrator);

        endpoints.MapPost("/requests/{id:guid}/termination/reschedule", async (
                Guid id,
                RescheduleRequest request,
                CurrentSession session,
                TerminationScheduleHandlers handlers,
                CancellationToken cancellationToken) =>
            {
                if (!DateOnly.TryParse(request.Date, CultureInfo.InvariantCulture, out var date))
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed, "The new date is an ISO date.", field: "date");
                }

                return Results.Ok(await handlers.RescheduleAsync(
                    id, date, request.Reason, session.Require().Id, cancellationToken));
            })
            .WithName("requests.termination.reschedule")
            .WithSummary("Move an approved departure to another day")
            .RequireRoles(RoleKeys.Direction, RoleKeys.RhManager, RoleKeys.Administrator);

        return endpoints;
    }
}
