using Cantera.Api.Security;
using Cantera.Application.Intakes;
using Cantera.Application.Mailboxes;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// CVS-02. The manual door for a CV that arrived somewhere other than the mailbox. The file is
/// validated and stored before the receipt is written, so a refused file leaves no row behind.
/// </summary>
public static class IntakeEndpoints
{
    private sealed record RouteIntakeRequest(Guid VacancyId, Guid ChannelId);

    private sealed record RejectIntakeRequest(string? Reason);

    public static IEndpointRouteBuilder MapIntakeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/intakes").WithTags("Intake");

        group.MapGet("/", async (IntakeQueries queries, CancellationToken cancellationToken) =>
                Results.Ok(await queries.ListAsync(cancellationToken)))
            .WithName("intakes.list")
            .WithSummary("Intake queue, oldest first")
            .RequireSignedIn();

        group.MapPost("/upload", async (
                IFormFile? file,
                UploadIntakeHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (file is null || file.Length == 0)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed, "The upload needs a file.", field: "file");
                }

                await using var content = file.OpenReadStream();

                var intake = await handler.HandleAsync(
                    content, file.FileName, file.ContentType, cancellationToken);

                return Results.Created($"/api/v1/intakes/{intake.Id}", intake);
            })
            .WithName("intakes.upload")
            .WithSummary("Upload a CV manually")
            .DisableAntiforgery()
            .RequireRateLimiting("uploads")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/route", async (
                Guid id,
                RouteIntakeRequest request,
                IntakeRoutingHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.RouteAsync(id, request.VacancyId, request.ChannelId, cancellationToken)))
            .WithName("intakes.route")
            .WithSummary("Route an intake to a vacancy and its source channel")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/reject", async (
                Guid id,
                RejectIntakeRequest request,
                IntakeRoutingHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.RejectAsync(id, request.Reason, cancellationToken)))
            .WithName("intakes.reject")
            .WithSummary("Reject an intake with a reason")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        endpoints.MapPost("/intake-mailbox/sync", async (
                SyncMailboxHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(cancellationToken)))
            .WithName("intakeMailbox.sync")
            .WithSummary("Poll the mailbox now")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }
}
