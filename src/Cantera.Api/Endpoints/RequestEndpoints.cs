using Cantera.Api.Security;
using Cantera.Application.Requests;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// REQ-01 and REQ-02. Raising a request is the requester's job, the recruiter may raise it for a
/// unit they serve, and the administrator may raise it for anyone. Everything else about a
/// request — submitting, deciding, cancelling — has its own route, because each one moves a state
/// machine and a route that does several things cannot be refused for the one that is wrong.
/// </summary>
public static class RequestEndpoints
{
    private sealed record CreateRequestRequest(
        string? Kind,
        Guid? PositionId,
        Guid TemplateId,
        short? Headcount,
        DateOnly? TargetStartDate,
        string? Justification,
        decimal? BudgetMonthly,
        string? FundingSource,
        Guid? ReplacesEmployeeId,
        Guid? OnBehalfOfEmployeeId);

    public static IEndpointRouteBuilder MapRequestEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/requests").WithTags("Requests");

        group.MapPost("/", async (
                CreateRequestRequest request,
                CurrentSession session,
                CreateRequestHandler handler,
                CancellationToken cancellationToken) =>
            {
                var created = await handler.HandleAsync(
                    session.Require().Id,
                    new CreateRequestCommand(
                        request.Kind,
                        request.PositionId,
                        request.TemplateId,
                        request.Headcount,
                        request.TargetStartDate,
                        request.Justification,
                        request.BudgetMonthly,
                        request.FundingSource,
                        request.ReplacesEmployeeId,
                        request.OnBehalfOfEmployeeId),
                    cancellationToken);

                return Results.Created($"/api/v1/requests/{created.Id}", created);
            })
            .WithName("requests.create")
            .WithSummary("Create a new-position or replacement request")
            .RequireRoles(RoleKeys.Requester, RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }
}
