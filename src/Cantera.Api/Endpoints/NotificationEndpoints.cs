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

    private sealed record EventChannelsRequest(bool? InApp, bool? Email, bool? Active);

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

        var inbox = endpoints.MapGroup("/in-app-notifications").WithTags("Notifications");

        inbox.MapGet("/", async (
                bool? unreadOnly,
                CurrentSession session,
                InAppNotificationHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.ListAsync(
                    session.Require().Id, unreadOnly ?? false, cancellationToken)))
            .WithName("inAppNotifications.list")
            .WithSummary("The signed-in account's notices, newest first")
            .RequireSignedIn();

        inbox.MapGet("/unread-count", async (
                CurrentSession session,
                InAppNotificationHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(new { count = await handler.CountUnreadAsync(session.Require().Id, cancellationToken) }))
            .WithName("inAppNotifications.unread")
            .WithSummary("The unread notices of the signed-in account")
            .RequireSignedIn();

        inbox.MapPost("/{id:guid}/read", async (
                Guid id,
                CurrentSession session,
                InAppNotificationHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.MarkReadAsync(id, session.Require().Id, cancellationToken)))
            .WithName("inAppNotifications.read")
            .WithSummary("Mark one notice as read")
            .RequireSignedIn();

        inbox.MapPost("/read-all", async (
                CurrentSession session,
                InAppNotificationHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(new { read = await handler.MarkAllReadAsync(session.Require().Id, cancellationToken) }))
            .WithName("inAppNotifications.readAll")
            .WithSummary("Mark every notice as read")
            .RequireSignedIn();

        var events = endpoints.MapGroup("/notification-events").WithTags("Notifications");

        events.MapGet("/", async (
                NotificationEventHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.ListAsync(cancellationToken)))
            .WithName("notificationEvents.list")
            .WithSummary("The event catalogue and its channels")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        events.MapPatch("/{key}", async (
                string key,
                EventChannelsRequest request,
                NotificationEventHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.UpdateAsync(
                    key,
                    request.InApp ?? true,
                    request.Email ?? true,
                    request.Active ?? true,
                    cancellationToken)))
            .WithName("notificationEvents.update")
            .WithSummary("Change the channels of one event or retire it")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        return endpoints;
    }
}
