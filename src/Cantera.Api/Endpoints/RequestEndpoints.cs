using Cantera.Api.Security;
using Cantera.Application.Requests;
using Cantera.Application.Vacancies;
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
        Guid? OnBehalfOfEmployeeId,
        DateOnly? TemporaryEndDate,
        Guid? ExtendsRequestId,
        Guid? TerminatesEmployeeId,
        DateOnly? TerminationDate,
        string? TerminationKind);

    private sealed record DecisionRequest(string? Decision, short? Level, string? Reason);

    private sealed record CancelRequest(string? Reason);

    private sealed record SubmitRequest(DateTimeOffset? SendAt);

    private sealed record AssignRequest(Guid? RecruiterUserId, string? Reason);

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
                    session.Require(),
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
                        request.OnBehalfOfEmployeeId,
                        request.TemporaryEndDate,
                        request.ExtendsRequestId,
                        request.TerminatesEmployeeId,
                        request.TerminationDate,
                        request.TerminationKind),
                    cancellationToken);

                return Results.Created($"/api/v1/requests/{created.Id}", created);
            })
            .WithName("requests.create")
            .WithSummary("Create a new-position or replacement request")
            .RequireRoles(RoleKeys.Requester, RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapGet("/summary", async (
                CurrentSession session,
                ListRequestsHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.SummaryAsync(session.Require(), cancellationToken)))
            .WithName("requests.summary")
            .WithSummary("Counts for the request inbox tabs")
            .RequireSignedIn();

        group.MapGet("/{id:guid}", async (Guid id, GetRequestHandler handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("requests.get")
            .WithSummary("Request with its approval trail and the approvers it waits for")
            .RequireSignedIn();

        group.MapGet("/", async (
                string? status,
                bool? awaitingMe,
                int? skip,
                int? take,
                string? cursor,
                CurrentSession session,
                ListRequestsHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(
                    session.Require(), status, awaitingMe ?? false, skip ?? 0, take ?? 200,
                    CursorQuery.Parse(cursor), cancellationToken)))
            .WithName("requests.list")
            .WithSummary("List headcount requests with status filters, or the ones waiting for me")
            .RequireSignedIn();

        group.MapPost("/{id:guid}/submit", async (
                Guid id,
                SubmitRequest? request,
                SubmitRequestHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, request?.SendAt, cancellationToken)))
            .WithName("requests.submit")
            .WithSummary("Submit for approval now or schedule it for a future instant")
            .RequireRoles(RoleKeys.Requester, RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapDelete("/{id:guid}/schedule", async (
                Guid id,
                CancelScheduleHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("requests.schedule.cancel")
            .WithSummary("Cancel a scheduled send and leave the request as a draft")
            .RequireRoles(RoleKeys.Requester, RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/decision", async (
                Guid id,
                DecisionRequest request,
                CurrentSession session,
                DecideRequestHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(
                    session.Require(),
                    new DecideRequestCommand(id, request.Decision, request.Level, request.Reason),
                    cancellationToken)))
            .WithName("requests.decide")
            .WithSummary("Approve or reject at the current approval level")
            // The approver is resolved from the reporting line, not from a role, so the route cannot
            // name it in advance: the use case decides who may answer this level.
            .RequireSignedIn();

        group.MapPost("/{id:guid}/cancel", async (
                Guid id,
                CancelRequest request,
                CurrentSession session,
                CancelRequestHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(
                    session.Require(),
                    new CancelRequestCommand(id, request.Reason),
                    cancellationToken)))
            .WithName("requests.cancel")
            .WithSummary("Cancel a request with a reason")
            // Requesting is data-driven here too: the requester may withdraw their own request and
            // an administrator anybody's, which is a fact about the row and not about the role.
            .RequireSignedIn();

        group.MapPost("/{id:guid}/vacancy", async (
                Guid id,
                CreateVacancyHandler handler,
                CancellationToken cancellationToken) =>
            {
                var created = await handler.HandleAsync(
                    new CreateVacancyCommand(id, null, null, null),
                    cancellationToken);

                return Results.Created($"/api/v1/vacancies/{created.Id}", created);
            })
            .WithName("requests.convert")
            .WithSummary("Convert an approved request into one vacancy, freezing its template")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/assignment", async (
                Guid id,
                AssignRequest request,
                AssignRequestHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (request.RecruiterUserId is not { } recruiterId || recruiterId == Guid.Empty)
                {
                    throw new Cantera.Domain.Common.DomainException(
                        Cantera.Domain.Common.ErrorCodes.ValidationFailed,
                        "The assignment names the recruiter.",
                        field: "recruiterUserId");
                }

                return Results.Ok(await handler.HandleAsync(id, recruiterId, request.Reason, cancellationToken));
            })
            .WithName("requests.assign")
            .WithSummary("Assign an approved request to a recruiter")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Direction, RoleKeys.Administrator);

        group.MapGet("/{id:guid}/assignment", async (
                Guid id,
                ReadAssignmentHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("requests.assignment")
            .WithSummary("The active recruiter assignment of a request")
            .RequireSignedIn();

        group.MapGet("/{id:guid}/timeline", async (
                Guid id,
                RequestTimelineHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("requests.timeline")
            .WithSummary("Normalized timeline of the request, including its assignments")
            .RequireSignedIn();

        var assignments = endpoints.MapGroup("/assignments").WithTags("Requests");

        assignments.MapGet("/queue", async (
                Guid? organizationId,
                AssignmentQueueHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.QueueAsync(organizationId, cancellationToken)))
            .WithName("assignments.queue")
            .WithSummary("Approved requests without an active recruiter")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Direction, RoleKeys.Administrator);

        assignments.MapGet("/load", async (
                Guid? organizationId,
                AssignmentQueueHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.LoadAsync(organizationId, cancellationToken)))
            .WithName("assignments.load")
            .WithSummary("Active assignments grouped by recruiter")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Direction, RoleKeys.Administrator);

        assignments.MapGet("/recruiters", async (
                AssignmentQueueHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.RecruitersAsync(cancellationToken)))
            .WithName("assignments.recruiters")
            .WithSummary("Active accounts holding the Recruiter role")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Direction, RoleKeys.Administrator);

        return endpoints;
    }
}
