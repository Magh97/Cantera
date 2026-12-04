using Cantera.Api.Security;
using Cantera.Application.Candidates;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// CAN-01 and CAN-04. The one door from a receipt to a person: name and consent, and the receipt
/// supplies what the sender already told us.
/// </summary>
public static class CandidateEndpoints
{
    private sealed record CreateCandidateRequest(
        Guid IntakeId,
        string? FullName,
        string? Email,
        string? Phone,
        string? NoticeVersion,
        bool? ConsentAccepted);

    public static IEndpointRouteBuilder MapCandidateEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/candidates").WithTags("Candidates");

        group.MapPost("/", async (
                CreateCandidateRequest request,
                CreateCandidateHandler handler,
                CancellationToken cancellationToken) =>
            {
                var candidate = await handler.HandleAsync(
                    request.IntakeId,
                    request.FullName,
                    request.Email,
                    request.Phone,
                    request.NoticeVersion,
                    request.ConsentAccepted,
                    cancellationToken);

                return Results.Created($"/api/v1/candidates/{candidate.Id}", candidate);
            })
            .WithName("candidates.create")
            .WithSummary("Create a candidate from an intake with consent")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }
}
