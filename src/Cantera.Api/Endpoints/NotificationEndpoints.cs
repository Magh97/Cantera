using Cantera.Api.Security;
using Cantera.Application.Notifications;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// NOT-01. The tenant's email templates: list, create and edit. Editing is a patch because a
/// template is corrected one field at a time, and the key plus locale is the identity.
/// </summary>
public static class NotificationEndpoints
{
    private sealed record CreateTemplateRequest(string? Key, string? Locale, string? Subject, string? Body);

    private sealed record UpdateTemplateRequest(string? Subject, string? Body, bool? Active);

    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/notification-templates").WithTags("Notifications");

        group.MapGet("/", async (NotificationTemplateHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.ListAsync(cancellationToken)))
            .WithName("notificationTemplates.list")
            .WithSummary("List email templates")
            .RequireRoles(RoleKeys.Administrator);

        group.MapPost("/", async (
                CreateTemplateRequest request,
                NotificationTemplateHandlers handler,
                CancellationToken cancellationToken) =>
            {
                var template = await handler.CreateAsync(
                    request.Key, request.Locale, request.Subject, request.Body, cancellationToken);

                return Results.Created($"/api/v1/notification-templates/{template.Id}", template);
            })
            .WithName("notificationTemplates.create")
            .WithSummary("Create an email template")
            .RequireRoles(RoleKeys.Administrator);

        group.MapPatch("/{id:guid}", async (
                Guid id,
                UpdateTemplateRequest request,
                NotificationTemplateHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.UpdateAsync(
                    id, request.Subject, request.Body, request.Active, cancellationToken)))
            .WithName("notificationTemplates.update")
            .WithSummary("Edit an email template")
            .RequireRoles(RoleKeys.Administrator);

        var log = endpoints.MapGroup("/notifications").WithTags("Notifications");

        log.MapGet("/log", async (
                string? status,
                NotificationQueueHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.ListAsync(status, cancellationToken)))
            .WithName("notifications.log")
            .WithSummary("Delivery log with status filter")
            .RequireRoles(RoleKeys.Administrator);

        log.MapPost("/{id:guid}/retry", async (
                Guid id,
                NotificationQueueHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.RetryAsync(id, cancellationToken)))
            .WithName("notifications.retry")
            .WithSummary("Retry a failed send")
            .RequireRoles(RoleKeys.Administrator);

        return endpoints;
    }
}
