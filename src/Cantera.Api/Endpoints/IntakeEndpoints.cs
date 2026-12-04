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
    public static IEndpointRouteBuilder MapIntakeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/intakes").WithTags("Intake");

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
