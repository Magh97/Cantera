using Cantera.Api.Security;
using Cantera.Application.Clients;
using Cantera.Application.Org.Organizations;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>V2-116 and V2-118. Placements, their fee status and the client fee profile.</summary>
public static class PlacementEndpoints
{
    private sealed record FeeStatusRequest(string? Status);

    private sealed record ClientProfileRequest(
        decimal? FeePercentage, string? ContactName, string? ContactEmail);

    private sealed record ClientUserRequest(string? Email, string? FullName, string? Password);

    public static IEndpointRouteBuilder MapPlacementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/placements", async (
                Guid? organizationId,
                DateOnly? from,
                DateOnly? to,
                CurrentSession session,
                OrganizationScopeContext allowed,
                PlacementHandlers handlers,
                CancellationToken cancellationToken) =>
            {
                var user = session.Require();
                var isTeam = user.Roles.Any(role =>
                    role is RoleKeys.Recruiter or RoleKeys.RhManager
                        or RoleKeys.Direction or RoleKeys.Administrator);

                if (!isTeam)
                {
                    if (organizationId is not { } organization)
                    {
                        throw new DomainException(
                            ErrorCodes.ValidationFailed, "The client organization is required.", "organizationId");
                    }

                    var scope = await allowed.AllowedAsync(cancellationToken);

                    if (scope is not null && !scope.Contains(organization))
                    {
                        throw new DomainException(
                            ErrorCodes.Forbidden, "The organization belongs to another client.", "organizationId");
                    }
                }

                return Results.Ok(await handlers.ListAsync(organizationId, from, to, cancellationToken));
            })
            .WithName("placements.list")
            .WithSummary("Placements with their client and fee")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Direction, RoleKeys.Administrator, RoleKeys.Client);

        endpoints.MapGet("/applications/{id:guid}/placement", async (
                Guid id,
                PlacementHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ReadForApplicationAsync(id, cancellationToken)))
            .WithName("placements.byApplication")
            .WithSummary("The placement of the application, or null")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Direction, RoleKeys.Administrator);

        endpoints.MapPatch("/placements/{id:guid}/fee", async (
                Guid id,
                FeeStatusRequest request,
                PlacementHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.SetFeeStatusAsync(id, request.Status, cancellationToken)))
            .WithName("placements.fee")
            .WithSummary("Mark the fee as pending or paid")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        endpoints.MapGet("/organizations/{id:guid}/client-profile", async (
                Guid id,
                ClientProfileHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ReadAsync(id, cancellationToken)))
            .WithName("client-profile.read")
            .WithSummary("The client's fee percentage and contact")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        endpoints.MapPut("/organizations/{id:guid}/client-profile", async (
                Guid id,
                ClientProfileRequest request,
                ClientProfileHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.SaveAsync(
                    id,
                    new ClientProfileCommand(request.FeePercentage, request.ContactName, request.ContactEmail),
                    cancellationToken)))
            .WithName("client-profile.save")
            .WithSummary("Change the client's fee percentage or contact")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        endpoints.MapGet("/reports/clients", async (
                DateOnly? from,
                DateOnly? to,
                ClientReportHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ReadAsync(from, to, cancellationToken)))
            .WithName("reports.clients")
            .WithSummary("Submissions, placements and fees per client")
            .RequireRateLimiting("reports")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Direction, RoleKeys.Administrator);

        endpoints.MapGet("/reports/clients/export", async (
                DateOnly? from,
                DateOnly? to,
                IClientReportExport export,
                CancellationToken cancellationToken) =>
            {
                var file = await export.ExportAsync(from, to, cancellationToken);
                return Results.File(file.Content, file.ContentType, file.FileName);
            })
            .WithName("reports.clients.export")
            .WithSummary("The client report as an XLSX")
            .RequireRateLimiting("exports")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Direction, RoleKeys.Administrator);

        endpoints.MapPost("/organizations/{id:guid}/client-users", async (
                Guid id,
                ClientUserRequest request,
                ClientUserHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.CreateAsync(
                    id, request.Email, request.FullName, request.Password, cancellationToken)))
            .WithName("client-users.create")
            .WithSummary("Create an account for the client organization")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        return endpoints;
    }
}
