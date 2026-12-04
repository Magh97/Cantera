using Cantera.Api.Security;
using Cantera.Application.Questionnaires;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>SCR-06 and SCR-07. Capturing answers is the recruiter's work; the screen returns the result and why.</summary>
public static class ApplicationEndpoints
{
    public static IEndpointRouteBuilder MapApplicationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/applications").WithTags("Applications");

        group.MapPost("/{id:guid}/screen", async (
                Guid id,
                ScreenApplicationCommand command,
                ScreenApplicationHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, command, cancellationToken)))
            .WithName("applications.screen")
            .WithSummary("Capture questionnaire answers and derive the screening result")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }
}
