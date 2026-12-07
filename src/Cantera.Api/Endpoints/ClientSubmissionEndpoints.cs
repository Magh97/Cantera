using Cantera.Api.Security;
using Cantera.Application.Clients;
using Cantera.Application.Org.Organizations;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>V2-111. The agency sends and withdraws; the client accepts or rejects.</summary>
public static class ClientSubmissionEndpoints
{
    private sealed record SendRequest(Guid OrganizationId);

    private sealed record ReasonRequest(string? Reason);

    public static IEndpointRouteBuilder MapClientSubmissionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/applications/{id:guid}/client-submissions", async (
                Guid id,
                ClientSubmissionHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ListForApplicationAsync(id, cancellationToken)))
            .WithName("client-submissions.list")
            .WithSummary("The submissions of the application, newest first")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Administrator);

        endpoints.MapPost("/applications/{id:guid}/client-submissions", async (
                Guid id,
                SendRequest request,
                CurrentSession session,
                ClientSubmissionHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.SendAsync(
                    id, request.OrganizationId, session.Require().Id, cancellationToken)))
            .WithName("client-submissions.send")
            .WithSummary("Send the application to a client organization")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Administrator);

        endpoints.MapGet("/client-submissions", async (
                Guid? organizationId,
                CurrentSession session,
                OrganizationScopeContext allowed,
                ClientSubmissionHandlers handlers,
                CancellationToken cancellationToken) =>
            {
                _ = session.Require();

                if (organizationId is not { } organization)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed,
                        "The client organization is required.",
                        "organizationId");
                }

                var scope = await allowed.AllowedAsync(cancellationToken);

                if (scope is not null && !scope.Contains(organization))
                {
                    throw new DomainException(
                        ErrorCodes.Forbidden, "The organization belongs to another client.", "organizationId");
                }

                return Results.Ok(await handlers.ListForOrganizationAsync(organization, cancellationToken));
            })
            .WithName("client-submissions.inbox")
            .WithSummary("The submissions of one client organization")
            .RequireRoles(RoleKeys.Client, RoleKeys.Administrator);

        endpoints.MapPost("/client-submissions/{id:guid}/accept", async (
                Guid id,
                CurrentSession session,
                ClientSubmissionHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.AcceptAsync(id, session.Require().Id, cancellationToken)))
            .WithName("client-submissions.accept")
            .WithSummary("Accept the submission as the client")
            .RequireRoles(RoleKeys.Client, RoleKeys.Administrator);

        endpoints.MapPost("/client-submissions/{id:guid}/reject", async (
                Guid id,
                ReasonRequest request,
                CurrentSession session,
                ClientSubmissionHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.RejectAsync(
                    id, request.Reason, session.Require().Id, cancellationToken)))
            .WithName("client-submissions.reject")
            .WithSummary("Reject the submission with a reason")
            .RequireRoles(RoleKeys.Client, RoleKeys.Administrator);

        endpoints.MapPost("/client-submissions/{id:guid}/withdraw", async (
                Guid id,
                ReasonRequest request,
                CurrentSession session,
                ClientSubmissionHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.WithdrawAsync(
                    id, request.Reason, session.Require().Id, cancellationToken)))
            .WithName("client-submissions.withdraw")
            .WithSummary("Withdraw the submission from the agency side")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Administrator);

        return endpoints;
    }
}
