using Cantera.Api.Security;
using Cantera.Application.Candidates;
using Cantera.Application.Health;
using Cantera.Application.Iam;
using Cantera.Application.Primitives;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Microsoft.AspNetCore.Mvc;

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

    private sealed record UpdateCandidateRequest(
        Patch<string> FullName,
        Patch<string?> Email,
        Patch<string?> Phone,
        Patch<bool> Blocked);

    private sealed record MergeCandidateRequest(Guid AbsorbedId);

    private sealed record ReviewDocumentRequest(string? Decision, string? Reason);

    private sealed record PortalAccessRequest(bool? Reissue);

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

        group.MapGet("/", async (
                string? name,
                string? email,
                Guid? stageId,
                Guid? channelId,
                int? skip,
                int? take,
                string? cursor,
                CandidateQueries queries,
                CancellationToken cancellationToken) =>
                Results.Ok(await queries.SearchAsync(
                    name, email, stageId, channelId, skip ?? 0, take ?? 100, cancellationToken,
                    CursorQuery.Parse(cursor))))
            .WithName("candidates.search")
            .WithSummary("Search candidates by name, email, stage or source channel")
            .RequireRateLimiting("search")
            .RequireSignedIn();

        group.MapGet("/{id:guid}", async (
                Guid id,
                CandidateQueries queries,
                CancellationToken cancellationToken) =>
                Results.Ok(await queries.GetAsync(id, cancellationToken)))
            .WithName("candidates.get")
            .WithSummary("Candidate with applications and timeline")
            .RequireSignedIn();

        group.MapPost("/{id:guid}/documents", async (
                Guid id,
                [FromForm] Guid documentTypeId,
                [FromForm] string? reason,
                IFormFile? file,
                UploadCandidateDocumentHandler handler,
                Cantera.Application.Abstractions.IAuditContext audit,
                CancellationToken cancellationToken) =>
            {
                if (file is null || file.Length == 0)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed, "The upload is empty.", field: "file");
                }

                await using var content = file.OpenReadStream();
                return Results.Ok(await handler.HandleAsync(
                    id,
                    documentTypeId,
                    content,
                    file.FileName,
                    file.ContentType,
                    reason,
                    audit.ActorId,
                    cancellationToken));
            })
            .WithName("candidates.documents.upload")
            .WithSummary("Upload a pending version of a candidate document")
            .DisableAntiforgery()
            .RequireRateLimiting("uploads")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapGet("/{id:guid}/record", async (
                Guid id,
                ReadCandidateRecordHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("candidates.record")
            .WithSummary("The candidate record with personal data, progress and documents")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapGet("/{id:guid}/documents", async (
                Guid id,
                ReadCandidateDocumentsHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("candidates.documents")
            .WithSummary("The document checklist of the candidate")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapGet("/{id:guid}/health", async (
                Guid id,
                string? purpose,
                ReadCandidateHealthHandler handler,
                Cantera.Application.Abstractions.IAuditContext audit,
                CancellationToken cancellationToken) =>
            {
                var actor = audit.ActorId
                    ?? throw new DomainException(ErrorCodes.Forbidden, "Reading health needs a signed-in account.");

                return Results.Ok(await handler.HandleAsync(id, actor, purpose, cancellationToken));
            })
            .WithName("candidates.health")
            .WithSummary("The candidate's health questionnaire and answers; the read is logged")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/documents/{documentId:guid}/review", async (
                Guid id,
                Guid documentId,
                ReviewDocumentRequest request,
                ReviewCandidateDocumentHandler handler,
                Cantera.Application.Abstractions.IAuditContext audit,
                CancellationToken cancellationToken) =>
            {
                var approve = request.Decision?.Trim().ToLowerInvariant() switch
                {
                    "approve" or "approved" => true,
                    "reject" or "rejected" => false,
                    _ => throw new DomainException(
                        ErrorCodes.ValidationFailed,
                        "The decision is approve or reject.",
                        field: "decision"),
                };

                var reviewer = audit.ActorId
                    ?? throw new DomainException(ErrorCodes.Forbidden, "The review needs a signed-in account.");

                return Results.Ok(await handler.HandleAsync(
                    id, documentId, approve, request.Reason, reviewer, cancellationToken));
            })
            .WithName("candidates.documents.review")
            .WithSummary("Approve or reject a candidate document with a reason")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/portal-access", async (
                Guid id,
                PortalAccessRequest request,
                SendPortalAccessHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, request.Reissue ?? false, cancellationToken)))
            .WithName("candidates.portalAccess")
            .WithSummary("Issue and send the portal link of the candidate")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapPut("/{id:guid}/photo", async (
                Guid id,
                IFormFile? file,
                UploadCandidatePhotoHandler handler,
                Cantera.Application.Abstractions.IAuditContext audit,
                CancellationToken cancellationToken) =>
            {
                if (file is null || file.Length == 0)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed, "The upload is empty.", field: "file");
                }

                await using var content = file.OpenReadStream();
                return Results.Ok(await handler.HandleAsync(
                    id, content, file.FileName, audit.ActorId, cancellationToken));
            })
            .WithName("candidates.photo.save")
            .WithSummary("Upload or replace the candidate photo")
            .DisableAntiforgery()
            .RequireRateLimiting("uploads")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapGet("/{id:guid}/photo", async (
                Guid id,
                ReadCandidatePhotoHandler handler,
                CancellationToken cancellationToken) =>
            {
                var content = await handler.OpenAsync(id, cancellationToken)
                    ?? throw new DomainException(ErrorCodes.NotFound, "The candidate has no photo.");

                return Results.File(content.Content, content.Mime, content.FileName);
            })
            .WithName("candidates.photo")
            .WithSummary("The current candidate photo")
            .RequireSignedIn();

        group.MapPatch("/{id:guid}", async (
                Guid id,
                UpdateCandidateRequest request,
                UpdateCandidateHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(
                    id,
                    new CandidateContactPatch(request.FullName, request.Email, request.Phone, request.Blocked),
                    cancellationToken)))
            .WithName("candidates.update")
            .WithSummary("Update the candidate's contact data")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/merge", async (
                Guid id,
                MergeCandidateRequest request,
                MergeCandidatesHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, request.AbsorbedId, cancellationToken)))
            .WithName("candidates.merge")
            .WithSummary("Merge a duplicate into this candidate")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/erase", async (
                Guid id,
                string? reason,
                CurrentSession session,
                AdminApprovalHandlers approvals,
                CancellationToken cancellationToken) =>
            {
                var approval = await approvals.RequestCandidateEraseAsync(
                    id, reason, session.Require().Id, cancellationToken);

                return Results.Json(approval, statusCode: StatusCodes.Status202Accepted);
            })
            .WithName("candidates.erase")
            .WithSummary("Request anonymization for a second administrator to approve")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }
}
