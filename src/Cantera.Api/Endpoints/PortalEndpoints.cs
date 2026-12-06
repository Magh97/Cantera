using Cantera.Api.Security;

namespace Cantera.Api.Endpoints;

/// <summary>
/// V2-013. The portal group. Its guard validates the portal audience and binds the candidate's
/// tenant; the routes here answer from that session and never from a user account.
/// </summary>
public static class PortalEndpoints
{
    public static IEndpointRouteBuilder MapPortalEndpoints(this IEndpointRouteBuilder endpoints)
    {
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
