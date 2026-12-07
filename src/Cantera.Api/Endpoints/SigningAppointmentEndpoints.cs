using Cantera.Api.Security;
using Cantera.Application.Contracts;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>V2-071. The signing appointments that lead to the contract.</summary>
public static class SigningAppointmentEndpoints
{
    private sealed record ScheduleRequest(
        DateTimeOffset ScheduledAt, short DurationMin, string? Mode, string? Place);

    private sealed record RescheduleRequest(
        DateTimeOffset ScheduledAt, short DurationMin, string? Mode, string? Place, string? Reason);

    private sealed record CancelRequest(string? Reason);

    public static IEndpointRouteBuilder MapSigningAppointmentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/applications/{id:guid}/signing-appointments", async (
                Guid id,
                SigningAppointmentHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ListAsync(id, cancellationToken)))
            .WithName("signing-appointments.list")
            .WithSummary("The signing appointments of the application, newest first")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Administrator);

        endpoints.MapPost("/applications/{id:guid}/signing-appointments", async (
                Guid id,
                ScheduleRequest request,
                CurrentSession session,
                SigningAppointmentHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ScheduleAsync(
                    id,
                    request.ScheduledAt,
                    request.DurationMin == 0 ? (short)30 : request.DurationMin,
                    request.Mode,
                    request.Place,
                    session.Require().Id,
                    cancellationToken)))
            .WithName("signing-appointments.schedule")
            .WithSummary("Schedule the signing appointment")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Administrator);

        endpoints.MapPost("/signing-appointments/{id:guid}/reschedule", async (
                Guid id,
                RescheduleRequest request,
                CurrentSession session,
                SigningAppointmentHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.RescheduleAsync(
                    id,
                    request.ScheduledAt,
                    request.DurationMin == 0 ? (short)30 : request.DurationMin,
                    request.Mode,
                    request.Place,
                    request.Reason,
                    session.Require().Id,
                    cancellationToken)))
            .WithName("signing-appointments.reschedule")
            .WithSummary("Move a scheduled signing appointment, keeping the previous one")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Administrator);

        endpoints.MapPost("/signing-appointments/{id:guid}/cancel", async (
                Guid id,
                CancelRequest request,
                CurrentSession session,
                SigningAppointmentHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.CancelAsync(
                    id, request.Reason, session.Require().Id, cancellationToken)))
            .WithName("signing-appointments.cancel")
            .WithSummary("Cancel a scheduled signing appointment with a reason")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Administrator);

        return endpoints;
    }
}
