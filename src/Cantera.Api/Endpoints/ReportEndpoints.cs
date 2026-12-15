using Cantera.Api.Security;
using Cantera.Application.Reports;

namespace Cantera.Api.Endpoints;

/// <summary>
/// RPT-01 to RPT-04. Four reads over one range. The handler validates the range once; the routes
/// only carry the two dates, so the screen and a saved link describe the same period.
/// </summary>
public static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/reports").WithTags("Reports");
        group.RequireRateLimiting("reports");

        group.MapGet("/funnel", async (
                DateOnly? from,
                DateOnly? to,
                ReportHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.FunnelAsync(from, to, cancellationToken)))
            .WithName("reports.funnel")
            .WithSummary("Funnel and conversion")
            .RequireSignedIn();

        group.MapGet("/time-to-fill", async (
                DateOnly? from,
                DateOnly? to,
                ReportHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.TimeToFillAsync(from, to, cancellationToken)))
            .WithName("reports.timeToFill")
            .WithSummary("Business days from approval to contract")
            .RequireSignedIn();

        group.MapGet("/cost-per-hire", async (
                DateOnly? from,
                DateOnly? to,
                ReportHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.CostPerHireAsync(from, to, cancellationToken)))
            .WithName("reports.costPerHire")
            .WithSummary("Publication cost divided by hires")
            .RequireSignedIn();

        group.MapGet("/sources", async (
                DateOnly? from,
                DateOnly? to,
                ReportHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.SourcesAsync(from, to, cancellationToken)))
            .WithName("reports.sources")
            .WithSummary("Effectiveness per source channel")
            .RequireSignedIn();

        group.MapGet("/sla", async (
                DateOnly? from,
                DateOnly? to,
                ReportHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.SlaAsync(from, to, cancellationToken)))
            .WithName("reports.sla")
            .WithSummary("Stage compliance with the business-day target")
            .RequireSignedIn();

        group.MapGet("/time-metrics", async (
                DateOnly? from,
                DateOnly? to,
                Guid? organizationId,
                Guid? recruiterId,
                CurrentSession session,
                ReportHandlers handler,
                CancellationToken cancellationToken) =>
            {
                var user = session.Require();
                var canSeeTeam = user.Roles.Any(role =>
                    role is Domain.Iam.RoleKeys.RhManager
                        or Domain.Iam.RoleKeys.Direction
                        or Domain.Iam.RoleKeys.Administrator);

                if (!canSeeTeam && recruiterId is { } asked && asked != user.Id)
                {
                    throw new Cantera.Domain.Common.DomainException(
                        Cantera.Domain.Common.ErrorCodes.Forbidden,
                        "A recruiter reads only their own time metrics.",
                        "recruiterId");
                }

                var scope = canSeeTeam ? recruiterId : user.Id;

                return Results.Ok(await handler.TimeMetricsAsync(
                    from, to, organizationId, scope, cancellationToken));
            })
            .WithName("reports.timeMetrics")
            .WithSummary("Response, aging, stage duration and time to fill")
            .RequireSignedIn();

        group.MapGet("/time-metrics/export", async (
                DateOnly? from,
                DateOnly? to,
                Guid? organizationId,
                Guid? recruiterId,
                CurrentSession session,
                ReportHandlers handler,
                CancellationToken cancellationToken) =>
            {
                var user = session.Require();
                var canSeeTeam = user.Roles.Any(role =>
                    role is Domain.Iam.RoleKeys.RhManager
                        or Domain.Iam.RoleKeys.Direction
                        or Domain.Iam.RoleKeys.Administrator);

                if (!canSeeTeam && recruiterId is { } asked && asked != user.Id)
                {
                    throw new Cantera.Domain.Common.DomainException(
                        Cantera.Domain.Common.ErrorCodes.Forbidden,
                        "A recruiter exports only their own time metrics.",
                        "recruiterId");
                }

                var scope = canSeeTeam ? recruiterId : user.Id;
                var file = await handler.ExportTimeMetricsAsync(
                    from, to, organizationId, scope, cancellationToken);

                return Results.File(file.Content, file.ContentType, file.FileName);
            })
            .WithName("reports.timeMetrics.export")
            .WithSummary("The time dashboard as an XLSX")
            .RequireRateLimiting("exports")
            .RequireSignedIn();

        group.MapGet("/rejections", async (
                DateOnly? from,
                DateOnly? to,
                ReportHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.RejectionsAsync(from, to, cancellationToken)))
            .WithName("reports.rejections")
            .WithSummary("Rejections by reason and stage")
            .RequireSignedIn();

        group.MapGet("/terminations", async (
                DateOnly? from,
                DateOnly? to,
                ReportHandlers handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.TerminationsAsync(from, to, cancellationToken)))
            .WithName("reports.terminations")
            .WithSummary("Terminations by kind, unit and month")
            .RequireSignedIn();

        return endpoints;
    }
}
