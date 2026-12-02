using Cantera.Api.Security;
using Cantera.Application.Catalogs.Publications;
using Cantera.Application.Primitives;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// TPL-07 and TPL-08. The channel catalog and the templates that fit it, which is what the
/// vacancy will render from in 0.1.3. Reading is open to any signed-in account; writing it is
/// the recruiter's and the administrator's.
/// </summary>
public static class PublicationEndpoints
{
    private sealed record ChannelRequest(string? Key, string? Name);

    private sealed record UpdateChannelRequest(Patch<string> Name, Patch<bool> Active);

    private sealed record TemplateRequest(
        Guid ChannelId,
        string? Name,
        string? TitlePattern,
        string? BodyTemplate,
        int CharacterLimit,
        IReadOnlyList<string>? RequiredFields,
        IReadOnlyDictionary<string, string>? SampleValues);

    public static IEndpointRouteBuilder MapPublicationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var channels = endpoints.MapGroup("/publication-channels").WithTags("Catalogs");
        var templates = endpoints.MapGroup("/publication-templates").WithTags("Catalogs");

        channels.MapGet("/", async (PublicationHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.ListChannelsAsync(cancellationToken)))
            .WithName("publicationChannels.list")
            .WithSummary("List publication channels")
            .RequireSignedIn();

        channels.MapPost("/", async (ChannelRequest request, PublicationHandlers handler, CancellationToken cancellationToken) =>
            {
                var channel = await handler.CreateChannelAsync(new ChannelDraft(request.Key, request.Name), cancellationToken);
                return Results.Created($"/api/v1/publication-channels/{channel.Id}", channel);
            })
            .WithName("publicationChannels.create")
            .WithSummary("Add a custom channel")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        channels.MapPatch("/{id:guid}", async (
                Guid id, UpdateChannelRequest request, PublicationHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.UpdateChannelAsync(id, request.Name, request.Active, cancellationToken)))
            .WithName("publicationChannels.update")
            .WithSummary("Rename or deactivate a channel")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        templates.MapGet("/", async (PublicationHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.ListTemplatesAsync(cancellationToken)))
            .WithName("publicationTemplates.list")
            .WithSummary("List publication templates per channel")
            .RequireSignedIn();

        templates.MapPost("/", async (TemplateRequest request, PublicationHandlers handler, CancellationToken cancellationToken) =>
            {
                var template = await handler.CreateTemplateAsync(Draft(request), cancellationToken);
                return Results.Created($"/api/v1/publication-templates/{template.Id}", template);
            })
            .WithName("publicationTemplates.create")
            .WithSummary("Create a publication template")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        templates.MapPatch("/{id:guid}", async (
                Guid id, TemplateRequest request, PublicationHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.UpdateTemplateAsync(id, Draft(request), cancellationToken)))
            .WithName("publicationTemplates.update")
            .WithSummary("Update a publication template")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }

    private static PublicationTemplateDraft Draft(TemplateRequest request) => new(
        request.ChannelId,
        request.Name,
        request.TitlePattern,
        request.BodyTemplate,
        request.CharacterLimit,
        request.RequiredFields,
        request.SampleValues);
}
