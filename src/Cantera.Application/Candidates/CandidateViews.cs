using Cantera.Application.Primitives;

namespace Cantera.Application.Candidates;

/// <summary>One application as a candidate screen shows it: where it stands and where it came from.</summary>
public sealed record CandidateApplicationView(
    Guid Id,
    Guid VacancyId,
    string Vacancy,
    Guid StageId,
    string Stage,
    string Status,
    DateTimeOffset CurrentSince,
    string? ScreeningResult,
    Guid SourceChannelId,
    string SourceChannelName,
    bool NeedsReview);

/// <summary>One line of the candidate timeline. The payload is the event's own JSON.</summary>
public sealed record CandidateEventView(
    string Kind,
    DateTimeOffset OccurredAt,
    Guid? ActorId,
    string? ActorName,
    string Payload);

/// <summary>CAN-01 and CAN-08. The profile, its applications and its timeline in one read.</summary>
public sealed record CandidateDetail(
    Guid Id,
    string FullName,
    string Email,
    string? Phone,
    bool Blocked,
    Guid? SourceChannelId,
    string? SourceChannelName,
    DateTimeOffset? AnonymizedAt,
    IReadOnlyList<CandidateApplicationView> Applications,
    IReadOnlyList<CandidateEventView> Timeline);

/// <summary>CAN-02. A search hit: the person and the applications that put them there.</summary>
public sealed record CandidateSummary(
    Guid Id,
    string FullName,
    string Email,
    string? Phone,
    bool Blocked,
    Guid? SourceChannelId,
    string? SourceChannelName,
    IReadOnlyList<CandidateApplicationView> Applications);

/// <summary>CAN-03. What a merge moved and what it had to drop because the survivor already had it.</summary>
public sealed record MergeResult(
    Guid SurvivorId,
    Guid AbsorbedId,
    int ApplicationsMoved,
    int ApplicationsDropped,
    int IntakesMoved);

/// <summary>CAN-02. The contact fields a PATCH may change; each has the three states of a patch.</summary>
public sealed record CandidateContactPatch(
    Patch<string> FullName,
    Patch<string?> Email,
    Patch<string?> Phone,
    Patch<bool> Blocked);
