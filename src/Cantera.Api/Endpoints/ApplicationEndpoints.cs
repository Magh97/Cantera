using Cantera.Api.Security;
using Cantera.Application.Candidates;
using Cantera.Application.Contracts;
using Cantera.Application.Interviews;
using Cantera.Application.Offers;
using Cantera.Application.Pipeline;
using Cantera.Application.Questionnaires;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using System.Text;
using System.Globalization;

namespace Cantera.Api.Endpoints;

/// <summary>SCR-06, SCR-07 and SCR-09. Capturing and rejecting are the recruiter's work.</summary>
public static class ApplicationEndpoints
{
    private sealed record RejectApplicationRequest(string? ReasonCode);

    private sealed record MoveApplicationRequest(Guid ToStageId, string? ReasonCode);

    private sealed record ExtendOfferRequest(DateOnly? ExpiresOn);

    private sealed record RespondOfferRequest(string? Response, string? Evidence);

    private sealed record ReopenApplicationRequest(string? Reason);

    private sealed record ProposeInterviewRequest(DateTimeOffset ScheduledAt, string? Note);

    private sealed record RespondProposalRequest(string? Decision, string? Reason);

    private sealed record RecordInterviewResultRequest(string? Result, string? Note);

    private sealed record RejectFinalistRequest(string? Reason);

    public static IEndpointRouteBuilder MapApplicationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/applications").WithTags("Applications");

        group.MapPost("/{id:guid}/screen", async (
                Guid id,
                ScreenApplicationCommand command,
                ScreenApplicationHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, command, cancellationToken)))
            .WithName("applications.screen")
            .WithSummary("Capture questionnaire answers and derive the screening result")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/reject", async (
                Guid id,
                RejectApplicationRequest request,
                RejectApplicationHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, request.ReasonCode, cancellationToken)))
            .WithName("applications.reject")
            .WithSummary("Reject an application with a reason code")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/reject", async (
                BulkRejectCommand command,
                BulkRejectHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(command, cancellationToken)))
            .WithName("applications.rejectBatch")
            .WithSummary("Reject several applications with one reason code and a per-row report")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/move", async (
                Guid id,
                MoveApplicationRequest request,
                MoveApplicationHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, request.ToStageId, request.ReasonCode, cancellationToken)))
            .WithName("applications.move")
            .WithSummary("Move the application to another allowed stage")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/reopen", async (
                Guid id,
                ReopenApplicationRequest request,
                ReopenApplicationHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, request.Reason, cancellationToken)))
            .WithName("applications.reopen")
            .WithSummary("Reopen a rejected application at the stage it left")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapGet("/{id:guid}/interviews", async (
                Guid id,
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ListAsync(id, cancellationToken)))
            .WithName("applications.interviews")
            .WithSummary("Interviews of an application")
            .RequireSignedIn();

        group.MapGet("/{id:guid}/documents", async (
                Guid id,
                DocumentChecklistQueries documents,
                CancellationToken cancellationToken) =>
                Results.Ok(await documents.HandleAsync(id, cancellationToken)))
            .WithName("applications.documents")
            .WithSummary("Hiring document checklist")
            .RequireSignedIn();

        group.MapPost("/{id:guid}/documents", async (
                Guid id,
                IFormFile? file,
                Guid? documentTypeId,
                UploadHiringDocumentHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (file is null || file.Length == 0)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed, "The upload needs a file.", field: "file");
                }

                await using var content = file.OpenReadStream();

                var document = await handler.HandleAsync(
                    id,
                    documentTypeId ?? Guid.Empty,
                    content,
                    file.FileName,
                    file.ContentType,
                    cancellationToken);

                return Results.Created($"/api/v1/applications/{id}/documents/{document.Id}", document);
            })
            .WithName("applications.uploadDocument")
            .WithSummary("Upload a hiring document for a required or optional type")
            .DisableAntiforgery()
            .RequireRateLimiting("uploads")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/contract", async (
                Guid id,
                IFormFile? file,
                string? signatureDate,
                string? signerName,
                string? contractType,
                string? startDate,
                Guid? templateId,
                string? endDate,
                RegisterContractHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (file is null || file.Length == 0)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed, "The contract needs its file.", field: "file");
                }

                if (!DateOnly.TryParse(signatureDate, CultureInfo.InvariantCulture, out var signed)
                    || !DateOnly.TryParse(startDate, CultureInfo.InvariantCulture, out var starts))
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed,
                        "The signature and start dates are ISO dates.",
                        field: "signatureDate");
                }

                DateOnly? ends = null;

                if (!string.IsNullOrWhiteSpace(endDate))
                {
                    if (!DateOnly.TryParse(endDate, CultureInfo.InvariantCulture, out var parsedEnd))
                    {
                        throw new DomainException(
                            ErrorCodes.ValidationFailed, "The end date is an ISO date.", field: "endDate");
                    }

                    ends = parsedEnd;
                }

                await using var content = file.OpenReadStream();

                var contract = await handler.HandleAsync(
                    id,
                    content,
                    file.FileName,
                    file.ContentType,
                    signed,
                    signerName,
                    contractType,
                    starts,
                    templateId,
                    ends,
                    cancellationToken);

                return Results.Created($"/api/v1/contracts/{contract.Id}", contract);
            })
            .WithName("applications.contract")
            .WithSummary("Register the signed contract and close the vacancy when full")
            .DisableAntiforgery()
            .RequireRateLimiting("uploads")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapGet("/{id:guid}/offer", async (
                Guid id,
                ReadOfferHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("applications.offer.read")
            .WithSummary("Read the offer of an application")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/offer", async (
                Guid id,
                CreateOfferCommand command,
                CreateOfferHandler handler,
                CancellationToken cancellationToken) =>
            {
                var offer = await handler.HandleAsync(id, command, cancellationToken);
                return Results.Created($"/api/v1/offers/{offer.Id}", offer);
            })
            .WithName("applications.offer")
            .WithSummary("Create an offer from the salary band")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        endpoints.MapPost("/offers/{id:guid}/extend", async (
                Guid id,
                ExtendOfferRequest request,
                ExtendOfferHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, request.ExpiresOn, cancellationToken)))
            .WithName("offers.extend")
            .WithSummary("Extend an offer with its expiry")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        endpoints.MapPost("/offers/{id:guid}/response", async (
                Guid id,
                RespondOfferRequest request,
                RespondOfferHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, request.Response, request.Evidence, cancellationToken)))
            .WithName("offers.response")
            .WithSummary("Record acceptance or decline of an offer")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        endpoints.MapGet("/offers/{id:guid}", async (
                Guid id,
                ReadOfferByIdHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("offers.read")
            .WithSummary("Read an offer by its id")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        endpoints.MapGet("/offers/{id:guid}/letter", async (
                Guid id,
                OfferLetterHandler handler,
                CancellationToken cancellationToken) =>
            {
                var letter = await handler.HandleAsync(id, cancellationToken);
                return Results.File(letter.Content, "application/pdf", letter.FileName);
            })
            .WithName("offers.letter")
            .WithSummary("Offer letter as a PDF")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        endpoints.MapGet("/contracts/{id:guid}", async (
                Guid id,
                ReadContractHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("contracts.read")
            .WithSummary("Read the registered contract of an application")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        endpoints.MapGet("/contracts/{id:guid}/verify", async (
                Guid id,
                VerifyContractHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("contracts.verify")
            .WithSummary("Recompute the contract hash and report a mismatch")
            .RequireSignedIn();

        group.MapPost("/{id:guid}/interviews", async (
                Guid id,
                ScheduleInterviewCommand command,
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
            {
                var interview = await handlers.ScheduleAsync(id, command, cancellationToken);
                return Results.Created($"/api/v1/interviews/{interview.Id}", interview);
            })
            .WithName("applications.scheduleInterview")
            .WithSummary("Schedule an interview with its panel")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapGet("/{id:guid}/interview-evaluator", async (
                Guid id,
                Guid stageId,
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.SuggestEvaluatorAsync(id, stageId, cancellationToken)))
            .WithName("applications.interviewEvaluator")
            .WithSummary("The hierarchy evaluator a stage proposes")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        endpoints.MapPatch("/interviews/{id:guid}", async (
                Guid id,
                ChangeInterviewCommand command,
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ChangeAsync(id, command, cancellationToken)))
            .WithName("interviews.change")
            .WithSummary("Reschedule or cancel an interview")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        endpoints.MapGet("/interviews/{id:guid}/proposals", async (
                Guid id,
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ProposalsAsync(id, cancellationToken)))
            .WithName("interviews.proposals")
            .WithSummary("The dates offered for an interview, newest first")
            .RequireSignedIn();

        endpoints.MapPost("/interviews/{id:guid}/proposals", async (
                Guid id,
                ProposeInterviewRequest request,
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ProposeAsync(
                    id, request.ScheduledAt, request.Note, cancellationToken)))
            .WithName("interviews.proposals.create")
            .WithSummary("Offer another date for an interview")
            .RequireSignedIn();

        endpoints.MapPost("/interview-proposals/{id:guid}/response", async (
                Guid id,
                RespondProposalRequest request,
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.RespondAsync(
                    id, request.Decision ?? string.Empty, request.Reason, cancellationToken)))
            .WithName("interview-proposals.respond")
            .WithSummary("Accept or reject a proposed date")
            .RequireSignedIn();

        endpoints.MapPost("/interviews/{id:guid}/feedback", async (
                Guid id,
                SubmitFeedbackCommand command,
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.SubmitFeedbackAsync(id, command, cancellationToken)))
            .WithName("interviews.feedback")
            .WithSummary("Submit structured feedback from a panel member")
            .RequireSignedIn();

        endpoints.MapGet("/interviews/{id:guid}/ics", async (
                Guid id,
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
            {
                var file = await handlers.IcsAsync(id, cancellationToken);
                return Results.File(
                    Encoding.UTF8.GetBytes(file.Content), "text/calendar; charset=utf-8", file.FileName);
            })
            .WithName("interviews.ics")
            .WithSummary("Calendar invitation for the interview")
            .RequireSignedIn();

        endpoints.MapGet("/interviewers", async (
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ListInterviewersAsync(cancellationToken)))
            .WithName("interviewers.list")
            .WithSummary("Accounts that can sit on an interview panel")
            .RequireSignedIn();

        endpoints.MapGet("/competencies", async (
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.ListCompetenciesAsync(cancellationToken)))
            .WithName("competencies.list")
            .WithSummary("The five weighted competencies")
            .RequireSignedIn();

        endpoints.MapGet("/interviews", async (
                DateTimeOffset? from,
                DateTimeOffset? to,
                Guid? interviewerId,
                bool? pendingOnly,
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.AgendaAsync(
                    from, to, interviewerId, pendingOnly ?? false, cancellationToken)))
            .WithName("interviews.agenda")
            .WithSummary("Scheduled interviews by day, optionally only mine")
            .RequireSignedIn();

        group.MapGet("/{id:guid}/finalist", async (
                Guid id,
                ReadFinalistHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("applications.finalist")
            .WithSummary("The finalist of the application, or null")
            .RequireSignedIn();

        group.MapGet("/{id:guid}/finalist/checklist", async (
                Guid id,
                ReadFinalistChecklistHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("applications.finalist.checklist")
            .WithSummary("The nine points that gate the validation")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/finalist", async (
                Guid id,
                CurrentSession session,
                ProposeFinalistHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, session.Require().Id, cancellationToken)))
            .WithName("applications.finalist.propose")
            .WithSummary("Propose the finalist of the application")
            .RequireSignedIn();

        endpoints.MapPost("/finalists/{id:guid}/confirm", async (
                Guid id,
                CurrentSession session,
                ConfirmFinalistHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, session.Require().Id, cancellationToken)))
            .WithName("finalists.confirm")
            .WithSummary("Confirm the proposed finalist")
            .RequireSignedIn();

        endpoints.MapPost("/finalists/{id:guid}/validate", async (
                Guid id,
                CurrentSession session,
                ValidateFinalistHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, session.Require().Id, cancellationToken)))
            .WithName("finalists.validate")
            .WithSummary("Validate the confirmed finalist")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        endpoints.MapPost("/finalists/{id:guid}/reject", async (
                Guid id,
                RejectFinalistRequest request,
                CurrentSession session,
                RejectFinalistHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(
                    id, request.Reason, session.Require().Id, cancellationToken)))
            .WithName("finalists.reject")
            .WithSummary("Reject the finalist with a reason")
            .RequireRoles(RoleKeys.RhManager, RoleKeys.Administrator);

        endpoints.MapPost("/interviews/{id:guid}/result", async (
                Guid id,
                RecordInterviewResultRequest request,
                InterviewHandlers handlers,
                CancellationToken cancellationToken) =>
                Results.Ok(await handlers.RecordResultAsync(
                    id, request.Result ?? string.Empty, request.Note, cancellationToken)))
            .WithName("interviews.result")
            .WithSummary("Record passed or failed with the note of the stage")
            .RequireSignedIn();

        return endpoints;
    }
}
