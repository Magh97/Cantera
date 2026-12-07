using Cantera.Api.Security;
using Cantera.Application.Contracts;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>V2-069. The contract templates RH and Administration maintain.</summary>
public static class ContractTemplateEndpoints
{
    private sealed record ContractTemplateRequest(
        string? Name, string? ContractType, string? Body, bool? Active);

    public static IEndpointRouteBuilder MapContractTemplateEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/contract-templates").WithTags("Contracts");

        group.MapGet("/", async (
                ContractTemplateHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ListAsync(cancellationToken)))
            .WithName("contract-templates.list")
            .WithSummary("Active and retired contract templates")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapPost("/", async (
                ContractTemplateRequest request,
                CurrentSession session,
                ContractTemplateHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.CreateAsync(
                    request.Name, request.ContractType, request.Body, session.Require().Id, cancellationToken)))
            .WithName("contract-templates.create")
            .WithSummary("Create a contract template")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapPatch("/{id:guid}", async (
                Guid id,
                ContractTemplateRequest request,
                CurrentSession session,
                ContractTemplateHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.UpdateAsync(
                    id,
                    request.Name,
                    request.ContractType,
                    request.Body,
                    request.Active ?? true,
                    session.Require().Id,
                    cancellationToken)))
            .WithName("contract-templates.update")
            .WithSummary("Change a contract template or retire it")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        return endpoints;
    }
}
