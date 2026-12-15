using Cantera.Api.Security;
using Cantera.Application.Candidates;
using Cantera.Application.Health;
using Cantera.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace Cantera.Api.Endpoints;
/// <summary>
/// V2-013 and V2-014. The portal group. Its guard validates the portal audience and binds the
/// candidate's tenant; the routes here answer from that session and never from a user account.
/// Sign-in is the one anonymous action, and it carries its own rate limit.
/// </summary>
public static class PortalEndpoints
{
    private sealed record PortalAuthRequest(Guid? AccessId, string? Curp);

    private sealed record HealthAnswerRequest(
        Guid QuestionId,
        Guid? OptionId,
        string? TextValue,
        decimal? NumberValue,
        bool? BooleanValue);

    private sealed record PortalHealthRequest(
        List<HealthAnswerRequest>? Answers,
        bool? Submit);

    public static IEndpointRouteBuilder MapPortalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/auth", async (
                PortalAuthRequest request,
                AnonymousTenant tenant,
                PortalAuthHandler handler,
                CancellationToken cancellationToken) =>
            {
                var identity = await tenant.RequireAsync(cancellationToken);
                var result = await handler.HandleAsync(
                    identity.Id,
                    request.AccessId ?? Guid.Empty,
                    request.Curp,
                    cancellationToken);

                return Results.Ok(new { accessToken = result.AccessToken, expiresIn = result.ExpiresIn });
            })
            .WithName("portal.auth")
            .WithSummary("Sign in to the portal with the access id and the CURP")
            .WithTags("Portal")
            .RequireRateLimiting("portal")
            .AllowAnonymous();

        endpoints.MapGet("/documents", async (
                CurrentPortalSession session,
                ReadPortalDocumentsHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(session.Require().CandidateId, cancellationToken)))
            .WithName("portal.documents")
            .WithSummary("The document checklist of the candidate")
            .WithTags("Portal")
            .RequirePortalSession();

        endpoints.MapPost("/documents", async (
                [FromForm] Guid documentTypeId,
                [FromForm] string? reason,
                IFormFile? file,
                CurrentPortalSession session,
                UploadCandidateDocumentHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (file is null || file.Length == 0)
                {
                    throw new DomainException(ErrorCodes.ValidationFailed, "The upload is empty.", field: "file");
                }

                await using var content = file.OpenReadStream();
                var document = await handler.HandleAsync(
                    session.Require().CandidateId,
                    documentTypeId,
                    content,
                    file.FileName,
                    file.ContentType,
                    reason,
                    uploadedBy: null,
                    cancellationToken);

                return Results.Ok(document);
            })
            .WithName("portal.documents.upload")
            .WithSummary("Upload a pending version of a candidate document")
            .WithTags("Portal")
            .DisableAntiforgery()
            .RequireRateLimiting("uploads")
            .RequirePortalSession();

        endpoints.MapGet("/progress", async (
                CurrentPortalSession session,
                ReadPortalProgressHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(session.Require().CandidateId, cancellationToken)))
            .WithName("portal.progress")
            .WithSummary("The record progress and the next step")
            .WithTags("Portal")
            .RequirePortalSession();

        endpoints.MapGet("/contract", async (
                CurrentPortalSession session,
                ReadPortalContractHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(session.Require().CandidateId, cancellationToken)))
            .WithName("portal.contract")
            .WithSummary("The signing appointment and the contract of the candidate")
            .WithTags("Portal")
            .RequirePortalSession();

        endpoints.MapGet("/health", async (
                CurrentPortalSession session,
                ReadPortalHealthHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(session.Require().CandidateId, cancellationToken)))
            .WithName("portal.health")
            .WithSummary("The published health questionnaire and the candidate's answers")
            .WithTags("Portal")
            .RequirePortalSession();

        endpoints.MapPut("/health", async (
                PortalHealthRequest request,
                CurrentPortalSession session,
                SavePortalHealthHandler handler,
                CancellationToken cancellationToken) =>
            {
                var answers = (request.Answers ?? [])
                    .Select(answer => new HealthAnswerInput(
                        answer.QuestionId,
                        answer.OptionId,
                        answer.TextValue,
                        answer.NumberValue,
                        answer.BooleanValue))
                    .ToList();

                return Results.Ok(await handler.HandleAsync(
                    session.Require().CandidateId,
                    answers,
                    request.Submit ?? false,
                    cancellationToken));
            })
            .WithName("portal.health.save")
            .WithSummary("Save the health draft or submit it")
            .WithTags("Portal")
            .RequirePortalSession();

        endpoints.MapGet("/record", async (
                CurrentPortalSession session,
                ReadPortalRecordHandler handler,
                CancellationToken cancellationToken) =>
            {
                var record = await handler.HandleAsync(
                    session.Require().CandidateId, cancellationToken);

                return Results.Ok(record);
            })
            .WithName("portal.record")
            .WithSummary("The candidate's record with its personal data and progress")
            .WithTags("Portal")
            .RequirePortalSession();

        endpoints.MapPut("/record", async (
                PortalRecordCommand command,
                CurrentPortalSession session,
                SavePortalRecordHandler handler,
                CancellationToken cancellationToken) =>
            {
                var record = await handler.HandleAsync(
                    session.Require().CandidateId, command, cancellationToken);

                return Results.Ok(record);
            })
            .WithName("portal.record.save")
            .WithSummary("Save the personal data of the candidate's record")
            .WithTags("Portal")
            .RequirePortalSession();

        endpoints.MapPut("/photo", async (
                IFormFile? file,
                CurrentPortalSession session,
                UploadCandidatePhotoHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (file is null || file.Length == 0)
                {
                    throw new DomainException(ErrorCodes.ValidationFailed, "The upload is empty.", field: "file");
                }

                await using var content = file.OpenReadStream();
                var photo = await handler.HandleAsync(
                    session.Require().CandidateId, content, file.FileName, uploadedBy: null, cancellationToken);

                return Results.Ok(photo);
            })
            .WithName("portal.photo.save")
            .WithSummary("Upload or replace the candidate photo")
            .WithTags("Portal")
            .DisableAntiforgery()
            .RequireRateLimiting("uploads")
            .RequirePortalSession();

        endpoints.MapGet("/photo", async (
                CurrentPortalSession session,
                ReadCandidatePhotoHandler handler,
                CancellationToken cancellationToken) =>
            {
                var content = await handler.OpenAsync(session.Require().CandidateId, cancellationToken)
                    ?? throw new DomainException(ErrorCodes.NotFound, "The candidate has no photo.");

                return Results.File(content.Content, content.Mime, content.FileName);
            })
            .WithName("portal.photo")
            .WithSummary("The current candidate photo")
            .WithTags("Portal")
            .RequirePortalSession();

        endpoints.MapGet("/session", (CurrentPortalSession session) =>
            {
                var claims = session.Require();
                return Results.Ok(new { candidateId = claims.CandidateId });
            })
            .WithName("portal.session")
            .WithSummary("The candidate behind the portal token")
            .WithTags("Portal")
            .RequirePortalSession();

        return endpoints;
    }
}

