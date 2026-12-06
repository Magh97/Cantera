using Cantera.Api.Security;
using Cantera.Application.Candidates;

namespace Cantera.Api.Endpoints;
/// <summary>
/// V2-013 and V2-014. The portal group. Its guard validates the portal audience and binds the
/// candidate's tenant; the routes here answer from that session and never from a user account.
/// Sign-in is the one anonymous action, and it carries its own rate limit.
/// </summary>
public static class PortalEndpoints
{
    private sealed record PortalAuthRequest(Guid? AccessId, string? Curp);

    public static IEndpointRouteBuilder MapPortalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/auth", async (
                PortalAuthRequest request,
                AnonymousTenant tenant,
                PortalAuthHandler handler,
                CancellationToken cancellationToken) =>
            {
                var identity = await tenant.RequireAsync(cancellationToken);
                var result = await handler.HandleAsync(
                    identity.Id,
                    request.AccessId ?? Guid.Empty,
                    request.Curp,
                    cancellationToken);

                return Results.Ok(new { accessToken = result.AccessToken, expiresIn = result.ExpiresIn });
            })
            .WithName("portal.auth")
            .WithSummary("Sign in to the portal with the access id and the CURP")
            .WithTags("Portal")
            .RequireRateLimiting("portal")
            .AllowAnonymous();

        endpoints.MapGet("/record", async (
                CurrentPortalSession session,
                ReadPortalRecordHandler handler,
                CancellationToken cancellationToken) =>
            {
                var record = await handler.HandleAsync(
                    session.Require().CandidateId, cancellationToken);

                return Results.Ok(record);
            })
            .WithName("portal.record")
            .WithSummary("The candidate's record with its personal data and progress")
            .WithTags("Portal")
            .RequirePortalSession();

        endpoints.MapPut("/record", async (
                PortalRecordCommand command,
                CurrentPortalSession session,
                SavePortalRecordHandler handler,
                CancellationToken cancellationToken) =>
            {
                var record = await handler.HandleAsync(
                    session.Require().CandidateId, command, cancellationToken);

                return Results.Ok(record);
            })
            .WithName("portal.record.save")
            .WithSummary("Save the personal data of the candidate's record")
            .WithTags("Portal")
            .RequirePortalSession();

        endpoints.MapGet("/session", (CurrentPortalSession session) =>
            {
                var claims = session.Require();
                return Results.Ok(new { candidateId = claims.CandidateId });
            })
            .WithName("portal.session")
            .WithSummary("The candidate behind the portal token")
            .WithTags("Portal")
            .RequirePortalSession();

        return endpoints;
    }
}

