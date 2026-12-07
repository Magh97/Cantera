using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;
using Cantera.Domain.Common;
using Cantera.Domain.Interviews;

namespace Cantera.Application.Interviews;

public sealed record InterviewPanelMember(Guid UserId, string FullName);

public sealed record FeedbackView(
    Guid Id,
    Guid InterviewerId,
    string InterviewerName,
    short Version,
    string Scores,
    decimal? WeightedScore,
    string Recommendation,
    string? Comment,
    DateTimeOffset SubmittedAt);

public sealed record InterviewView(
    Guid Id,
    Guid ApplicationId,
    string? StageName,
    DateTimeOffset ScheduledAt,
    short DurationMin,
    string Mode,
    string? Location,
    string Status,
    string? Result,
    Guid CreatedBy,
    decimal? WeightedScore,
    IReadOnlyList<InterviewPanelMember> Panel,
    IReadOnlyList<FeedbackView> Feedback);

public sealed record ScheduleInterviewCommand(
    DateTimeOffset ScheduledAt,
    short DurationMin,
    string? Mode,
    string? Location,
    IReadOnlyList<Guid>? Panel,
    Guid? StageId = null);

public sealed record ChangeInterviewCommand(
    DateTimeOffset? ScheduledAt,
    short? DurationMin,
    string? Mode,
    string? Location,
    string? Status,
    string? Reason);

public sealed record SubmitFeedbackCommand(JsonObject? Scores, string? Recommendation, string? Comment);

public sealed record CalendarFile(string Content, string FileName);

public sealed record InterviewerView(Guid UserId, string FullName, string Email);

/// <summary>V2-057. A date offered for an interview and its answer.</summary>
public sealed record InterviewProposalView(
    Guid Id,
    Guid InterviewId,
    DateTimeOffset ScheduledAt,
    string Status,
    string? Reason,
    Guid ProposedBy,
    string? ProposedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RespondedAt);

public sealed record CompetencyView(string Key, string Name, decimal Weight, short Position);

/// <summary>
/// V2-064. One line of the agenda: the date, the candidate, the stage and its result, with the panel
/// that evaluates it. The result is null until a panel member records it.
/// </summary>
public sealed record AgendaEntry(
    Guid Id,
    Guid ApplicationId,
    Guid CandidateId,
    Guid VacancyId,
    string CandidateName,
    string VacancyTitle,
    DateTimeOffset ScheduledAt,
    short DurationMin,
    string Mode,
    string? Location,
    string Status,
    int PanelCount,
    string? Stage,
    string? Result,
    IReadOnlyList<string> Panel);

public interface IInterviewDirectory
{
    Task<IReadOnlyList<InterviewView>> ListAsync(Guid applicationId, CancellationToken cancellationToken);

    Task<InterviewView> ScheduleAsync(
        Guid applicationId, ScheduleInterviewCommand command, Guid actorId, CancellationToken cancellationToken);

    Task<InterviewView> ChangeAsync(
        Guid interviewId, ChangeInterviewCommand command, Guid actorId, CancellationToken cancellationToken);

    Task<FeedbackView> SubmitFeedbackAsync(
        Guid interviewId, SubmitFeedbackCommand command, Guid actorId, CancellationToken cancellationToken);

    Task<CalendarFile> IcsAsync(Guid interviewId, CancellationToken cancellationToken);

    Task<IReadOnlyList<InterviewerView>> ListInterviewersAsync(CancellationToken cancellationToken);

    /// <summary>V2-056. The hierarchy suggestion for a stage, or null when nobody holds that level.</summary>
    Task<InterviewEvaluatorSuggestion?> SuggestEvaluatorAsync(
        Guid applicationId, Guid stageId, CancellationToken cancellationToken);

    /// <summary>V2-057. The proposals of one interview, newest first, with their answer.</summary>
    Task<IReadOnlyList<InterviewProposalView>> ProposalsAsync(
        Guid interviewId, CancellationToken cancellationToken);

    Task<InterviewProposalView> ProposeAsync(
        Guid interviewId, DateTimeOffset scheduledAt, string? note, Guid actorId, CancellationToken cancellationToken);

    Task<InterviewProposalView> RespondAsync(
        Guid proposalId, string decision, string? reason, Guid actorId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CompetencyView>> ListCompetenciesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<AgendaEntry>> AgendaAsync(
        DateTimeOffset? from,
        DateTimeOffset? until,
        Guid? interviewerId,
        bool pendingOnly,
        CancellationToken cancellationToken);

    /// <summary>V2-059. The panel member closes the stage with passed or failed and a note.</summary>
    Task<InterviewView> RecordResultAsync(
        Guid interviewId, string result, string? note, Guid actorId, CancellationToken cancellationToken);
}

/// <summary>
/// ITV-01 and ITV-02. Scheduling validates the slot, the mode, the place and the panel before the
/// directory looks for overlaps; the conflict is the directory's question because it needs every
/// other interview of the same interviewers.
/// </summary>
public sealed class InterviewHandlers(IInterviewDirectory interviews, IAuditContext auditContext)
{
    private static readonly Dictionary<string, InterviewMode> Modes = new(StringComparer.Ordinal)
    {
        ["in_person"] = InterviewMode.InPerson,
        ["phone"] = InterviewMode.Phone,
        ["video"] = InterviewMode.Video,
    };

    public Task<IReadOnlyList<InterviewView>> ListAsync(Guid applicationId, CancellationToken cancellationToken) =>
        interviews.ListAsync(applicationId, cancellationToken);

    public Task<InterviewView> ScheduleAsync(
        Guid applicationId, ScheduleInterviewCommand command, CancellationToken cancellationToken)
    {
        if (command.ScheduledAt == default)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The interview needs a date and time.", field: "scheduledAt");
        }

        if (command.DurationMin is < 15 or > 480)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The duration is 15 to 480 minutes.", field: "durationMin");
        }

        if (!Modes.TryGetValue(command.Mode ?? string.Empty, out var mode))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The mode is in_person, phone or video.", field: "mode");
        }

        var location = (command.Location ?? string.Empty).Trim();

        if (mode is InterviewMode.InPerson or InterviewMode.Video && location.Length == 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                mode == InterviewMode.InPerson
                    ? "An in-person interview needs a place."
                    : "A video interview needs a link.",
                field: "location");
        }

        var panel = (command.Panel ?? []).Distinct().ToList();

        if (panel.Count == 0 && command.StageId is null)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "An interview needs at least one interviewer.", field: "panel");
        }

        if (panel.Count > 10)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "A panel holds at most ten interviewers.", field: "panel");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("Scheduling an interview has an actor; the endpoint is not guarded.");

        return interviews.ScheduleAsync(
            applicationId,
            command with
            {
                DurationMin = command.DurationMin,
                Mode = command.Mode,
                Location = location.Length == 0 ? null : location,
                Panel = panel,
            },
            actorId,
            cancellationToken);
    }

    public Task<InterviewView> ChangeAsync(
        Guid interviewId, ChangeInterviewCommand command, CancellationToken cancellationToken)
    {
        var cancelling = string.Equals(command.Status, "cancelled", StringComparison.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(command.Status) && !cancelling)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The only status a PATCH may set is cancelled.", field: "status");
        }

        if (cancelling)
        {
            var reason = (command.Reason ?? string.Empty).Trim();

            if (reason.Length == 0)
            {
                throw new DomainException(
                    ErrorCodes.RejectionReasonRequired,
                    "Cancelling an interview needs a reason.",
                    field: "reason");
            }

            var actor = auditContext.ActorId
                ?? throw new InvalidOperationException("Cancelling an interview has an actor; the endpoint is not guarded.");

            return interviews.ChangeAsync(
                interviewId, command with { Reason = reason }, actor, cancellationToken);
        }

        if (command.ScheduledAt is null && command.DurationMin is null
            && string.IsNullOrWhiteSpace(command.Mode) && command.Location is null)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A reschedule needs a date, a duration, a mode or a location.",
                field: "scheduledAt");
        }

        if (command.DurationMin is { } duration && duration is < 15 or > 480)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The duration is 15 to 480 minutes.", field: "durationMin");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("A reschedule has an actor; the endpoint is not guarded.");

        return interviews.ChangeAsync(interviewId, command, actorId, cancellationToken);
    }

    public Task<FeedbackView> SubmitFeedbackAsync(
        Guid interviewId, SubmitFeedbackCommand command, CancellationToken cancellationToken)
    {
        var recommendation = (command.Recommendation ?? string.Empty).Trim() switch
        {
            "hire" => Recommendation.Hire,
            "no_hire" => Recommendation.NoHire,
            "undecided" => Recommendation.Undecided,
            _ => throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The recommendation is hire, no_hire or undecided.",
                field: "recommendation"),
        };

        if (command.Scores is null || command.Scores.Count == 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "Feedback needs the five competency scores.", field: "scores");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("Feedback has an author; the endpoint is not guarded.");

        return interviews.SubmitFeedbackAsync(
            interviewId,
            command with
            {
                Recommendation = recommendation == Recommendation.Hire
                    ? "hire"
                    : recommendation == Recommendation.NoHire ? "no_hire" : "undecided",
                Comment = string.IsNullOrWhiteSpace(command.Comment) ? null : command.Comment.Trim(),
            },
            actorId,
            cancellationToken);
    }

    public Task<CalendarFile> IcsAsync(Guid interviewId, CancellationToken cancellationToken) =>
        interviews.IcsAsync(interviewId, cancellationToken);

    public Task<IReadOnlyList<InterviewerView>> ListInterviewersAsync(CancellationToken cancellationToken) =>
        interviews.ListInterviewersAsync(cancellationToken);

    public Task<InterviewEvaluatorSuggestion?> SuggestEvaluatorAsync(
        Guid applicationId, Guid stageId, CancellationToken cancellationToken) =>
        interviews.SuggestEvaluatorAsync(applicationId, stageId, cancellationToken);

    public Task<IReadOnlyList<InterviewProposalView>> ProposalsAsync(
        Guid interviewId, CancellationToken cancellationToken) =>
        interviews.ProposalsAsync(interviewId, cancellationToken);

    public Task<InterviewProposalView> ProposeAsync(
        Guid interviewId,
        DateTimeOffset scheduledAt,
        string? note,
        CancellationToken cancellationToken)
    {
        if (scheduledAt == default)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The proposal needs a date and time.", field: "scheduledAt");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("Proposing a date has an actor; the endpoint is not guarded.");

        return interviews.ProposeAsync(interviewId, scheduledAt, note, actorId, cancellationToken);
    }

    public Task<InterviewProposalView> RespondAsync(
        Guid proposalId, string decision, string? reason, CancellationToken cancellationToken)
    {
        var normalized = (decision ?? string.Empty).Trim().ToLowerInvariant();

        if (normalized is not ("accepted" or "rejected"))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The answer is 'accepted' or 'rejected'.", field: "decision");
        }

        var why = (reason ?? string.Empty).Trim();

        if (normalized == "rejected" && why.Length < 10)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A rejection needs a reason of at least 10 characters.",
                field: "reason");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("Answering a proposal has an actor; the endpoint is not guarded.");

        return interviews.RespondAsync(proposalId, normalized, why.Length == 0 ? null : why, actorId, cancellationToken);
    }

    public Task<IReadOnlyList<CompetencyView>> ListCompetenciesAsync(CancellationToken cancellationToken) =>
        interviews.ListCompetenciesAsync(cancellationToken);

    public Task<IReadOnlyList<AgendaEntry>> AgendaAsync(
        DateTimeOffset? from,
        DateTimeOffset? until,
        Guid? interviewerId,
        bool pendingOnly,
        CancellationToken cancellationToken) =>
        interviews.AgendaAsync(from, until, interviewerId, pendingOnly, cancellationToken);

    public Task<InterviewView> RecordResultAsync(
        Guid interviewId, string result, string? note, CancellationToken cancellationToken)
    {
        var normalized = (result ?? string.Empty).Trim().ToLowerInvariant();

        if (normalized is not ("passed" or "failed"))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The result is 'passed' or 'failed'.", field: "result");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("A result has an actor; the endpoint is not guarded.");

        return interviews.RecordResultAsync(
            interviewId, normalized, string.IsNullOrWhiteSpace(note) ? null : note.Trim(), actorId, cancellationToken);
    }
}
