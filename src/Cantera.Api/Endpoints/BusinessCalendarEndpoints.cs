using Cantera.Api.Security;
using Cantera.Application.Org.Calendar;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>V2-091. The working calendar of one business organization.</summary>
public static class BusinessCalendarEndpoints
{
    private sealed record HolidayRequest(string? Date, string? Name);

    private sealed record CalendarRequest(IReadOnlyList<HolidayRequest>? Holidays);

    public static IEndpointRouteBuilder MapBusinessCalendarEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/organizations/{id:guid}/business-calendar", async (
                Guid id,
                BusinessCalendarHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ReadAsync(id, cancellationToken)))
            .WithName("business-calendar.read")
            .WithSummary("The organization's holidays; weekends are fixed")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        endpoints.MapPut("/organizations/{id:guid}/business-calendar", async (
                Guid id,
                CalendarRequest request,
                BusinessCalendarHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ReplaceAsync(
                    id,
                    (request.Holidays ?? [])
                        .Select(row => new BusinessHolidayDraft(row.Date, row.Name))
                        .ToList(),
                    cancellationToken)))
            .WithName("business-calendar.replace")
            .WithSummary("Replace the organization's holidays")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        return endpoints;
    }
}
