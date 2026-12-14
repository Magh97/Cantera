using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Templates;
using Cantera.Application.Iam.Users;
using Cantera.Application.Org;
using Cantera.Application.Org.Employees;
using Cantera.Application.Org.Organizations;
using Cantera.Application.Vacancies;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Domain.Requests;

namespace Cantera.Application.Requests;

public sealed record RequestView(
    Guid Id,
    string Folio,
    RequestKind Kind,
    string Status,
    Guid UnitId,
    Guid TemplateId,
    Guid PositionId,
    short Headcount,
    DateOnly? TargetStartDate,
    string Justification,
    decimal BudgetMonthly,
    string FundingSource,
    Guid? ReplacesEmployeeId,
    Guid? OnBehalfOfEmployeeId,
    DateOnly? TemporaryEndDate,
    Guid? ExtendsRequestId,
    Guid? TerminatesEmployeeId,
    DateOnly? TerminationDate,
    TerminationKind? TerminationKind,
    DateTimeOffset? ScheduledAt,
    DateTimeOffset? SentAt,
    short ApprovalRound,
    Guid RequesterId,
    DateTimeOffset CreatedAt)
{
    public static RequestView From(HeadcountRequest request) => new(
        request.Id,
        request.Folio,
        request.Kind,
        HeadcountRequest.WordOf(request.Status),
        request.UnitId,
        request.TemplateId,
        request.PositionId,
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
        request.TerminationKind,
        request.ScheduledAt,
        request.SentAt,
        request.ApprovalRound,
        request.RequesterId,
        request.CreatedAt);
}

/// <summary>What the screen sends. Ids are optional only where the kind decides them.</summary>
public sealed record CreateRequestCommand(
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

public sealed record DecideRequestCommand(Guid Id, string? Decision, short? Level, string? Reason);

public sealed record CancelRequestCommand(Guid Id, string? Reason);

public sealed record ApprovalView(
    short Round,
    short Level,
    string Decision,
    string? Reason,
    Guid? ActorId,
    string? ActorName,
    string RoleAtDecision,
    DateTimeOffset DecidedAt);

/// <summary>
/// ORG-09. Whose behalf the request is raised on, and who that person reports to, because "a favor
/// de Ana" without "y su jefe es Beto" is a request the approver has to phone about.
/// </summary>
public sealed record OnBehalfOfView(Guid EmployeeId, string Name, string? ManagerName);

/// <summary>
/// REQ-08. The request, its trail in the order it happened, and who each pending level waits for.
/// The chain is part of the payload because FLOWS.md F1 promises it: a request that says "pending"
/// without saying "waiting for whom" is a request somebody has to phone about.
///
/// <c>VacancyId</c> is the other half of that promise: once the request became a vacancy, the
/// screen must be able to offer the vacancy and stop offering the conversion it can no longer do.
/// </summary>
public sealed record RequestDetail(
    RequestView Request,
    IReadOnlyList<ApprovalView> Approvals,
    IReadOnlyList<ExpectedApprover> Chain,
    OnBehalfOfView? OnBehalfOf,
    string? RequesterName,
    Guid? VacancyId);

/// <summary>
/// A row of the list. <c>Level</c> and <c>WaitingFor</c> say who the request is stopped at, and
/// <c>CanDecide</c> says whether the account reading it is that person — the inbox filters on it, so
/// the tray only offers decisions the decision would accept.
/// </summary>
public sealed record RequestListItem(
    RequestView Request,
    short? Level,
    ExpectedApprover? WaitingFor,
    bool CanDecide);

/// <summary>The two counts the inbox tabs print: every visible request and the ones this account can decide.</summary>
public sealed record RequestSummary(int All, int AwaitingMe);

public interface IRequestDirectory
{
    Task<RequestView> AddAsync(HeadcountRequest request, CancellationToken cancellationToken);

    Task<HeadcountRequest?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Newest first, optionally one state. The inbox and the list read the same call.</summary>
    Task<IReadOnlyList<HeadcountRequest>> ListAsync(RequestStatus? status, CancellationToken cancellationToken);

    /// <summary>V2-009. Null organizations means every organization of the tenant.</summary>
    Task<IReadOnlyList<HeadcountRequest>> ListVisibleAsync(
        RequestStatus? status,
        IReadOnlySet<Guid>? organizations,
        CancellationToken cancellationToken,
        int skip = 0,
        int take = 200,
        Guid? cursor = null);

    /// <summary>The size of the list the account can see, without loading its rows.</summary>
    Task<int> CountVisibleAsync(
        RequestStatus? status,
        IReadOnlySet<Guid>? organizations,
        CancellationToken cancellationToken);

    /// <summary>The pending requests of the account, for the inbox count.</summary>
    Task<IReadOnlyList<HeadcountRequest>> ListPendingVisibleAsync(
        IReadOnlySet<Guid>? organizations,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ApprovalView>> ApprovalsAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>
    /// The same trail for several requests in two queries. The list used to ask per request,
    /// which turned a backlog into hundreds of round trips (NFR-1.1).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<ApprovalView>>> ApprovalsForAsync(
        IReadOnlyCollection<Guid> requestIds, CancellationToken cancellationToken);

    Task<RequestView> SubmitAsync(
        HeadcountRequest request,
        RequestApproval? automatic,
        IReadOnlyList<RequestNotification> notifications,
        CancellationToken cancellationToken);

    Task<RequestView> ScheduleAsync(HeadcountRequest request, CancellationToken cancellationToken);

    Task<RequestView> CancelScheduleAsync(HeadcountRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// V2-048. The drafts whose scheduled instant has arrived and that have not left yet, oldest
    /// first. The job sends them through the same path as a manual submission.
    /// </summary>
    Task<IReadOnlyList<HeadcountRequest>> DueScheduledAsync(
        DateTimeOffset now, CancellationToken cancellationToken);

    Task<RequestView> CancelAsync(HeadcountRequest request, string reason, CancellationToken cancellationToken);

    /// <summary>
    /// The decision row and the request's new state are one transaction, with the audit entry, and
    /// the unique key on (request, round, level) is behind both: a second decision at the same
    /// level cannot be written even if two callers thought they were first. The outbox rows join
    /// the same transaction, so a message never announces a decision that rolled back.
    /// </summary>
    Task<RequestView> DecideAsync(
        HeadcountRequest request,
        RequestApproval approval,
        IReadOnlyList<RequestNotification> notifications,
        CancellationToken cancellationToken);
}

/// <summary>
/// REQ-01, REQ-02 and REQ-03. Two shapes, one use case: a new position names the chair, a
/// replacement derives it from the person who left, and in both cases the template must be the
/// one that belongs to that chair — a template from another position is a vacancy nobody asked
/// for, published under the wrong title.
///
/// The departure is read, never trusted from the body: a replacement whose employee is not
/// terminated is refused with <c>REPLACEMENT_EMPLOYEE_REQUIRED</c>, which is the code the client
/// already knows.
/// </summary>
public sealed class CreateRequestHandler(
    IRequestDirectory requests,
    IPositionDirectory positions,
    ITemplateDirectory templates,
    IEmployeeDirectory employees,
    IUnitDirectory units,
    OrganizationScopeContext visible,
    ICurrentTenant currentTenant)
{
    public async Task<RequestView> HandleAsync(
        SessionUser actor, CreateRequestCommand command, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A request is raised inside a tenant; none is bound.");

        var kind = ParseKind(command.Kind);
        var allowed = await visible.AllowedAsync(cancellationToken);

        Guid positionId;
        var templateId = command.TemplateId;
        DateOnly? targetStartDate = command.TargetStartDate;
        var extendedApprovedTemporary = false;
        DateOnly? extendedEnd = null;
        var terminatedActive = false;

        switch (kind)
        {
            case RequestKind.New:
                if (command.ReplacesEmployeeId is not null)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed,
                        "A new-position request does not replace anybody.",
                        field: "replacesEmployeeId");
                }

                if (command.PositionId is not { } asked || asked == Guid.Empty)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed,
                        "A new-position request names the position it opens.",
                        field: "positionId");
                }

                positionId = asked;
                break;

            case RequestKind.Replacement:
                var departed = command.ReplacesEmployeeId is { } id && id != Guid.Empty
                    ? await employees.FindAsync(id, cancellationToken)
                    : null;

                if (departed is null)
                {
                    throw new DomainException(
                        ErrorCodes.ReplacementEmployeeRequired,
                        "A replacement names an employee of this tenant who has left.",
                        field: "replacesEmployeeId");
                }

                if (departed.Status != EmployeeStatus.Terminated)
                {
                    throw new DomainException(
                        ErrorCodes.ReplacementEmployeeRequired,
                        "That employee is still on the roster; a replacement needs somebody who has left.",
                        field: "replacesEmployeeId");
                }

                if (command.PositionId is { } requestedPosition && requestedPosition != departed.PositionId)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed,
                        "A replacement inherits the position of the person who left.",
                        field: "positionId");
                }

                positionId = departed.PositionId;
                // ORG-10: the exit date travels with the replacement, so the vacancy it becomes is
                // dated by what happened, not by what somebody typed months later.
                targetStartDate = departed.TerminationDate;
                break;

            case RequestKind.Temporary:
                if (command.ReplacesEmployeeId is not null)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed,
                        "A temporary request does not replace anybody.",
                        field: "replacesEmployeeId");
                }

                if (command.PositionId is not { } temporaryPosition || temporaryPosition == Guid.Empty)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed,
                        "A temporary request names the position it opens.",
                        field: "positionId");
                }

                positionId = temporaryPosition;
                break;

            case RequestKind.Extension:
                var extended = command.ExtendsRequestId is { } extendedId && extendedId != Guid.Empty
                    ? await requests.FindAsync(extendedId, cancellationToken)
                    : null;

                if (extended is null)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed,
                        "The temporary request to prolong does not exist.",
                        field: "extendsRequestId");
                }

                if (allowed is not null)
                {
                    var extendedUnit = await units.FindAsync(extended.UnitId, cancellationToken);

                    if (extendedUnit?.OrganizationId is not { } extendedOrganization
                        || !allowed.Contains(extendedOrganization))
                    {
                        throw new DomainException(
                            ErrorCodes.NotFound,
                            "The temporary request to prolong does not exist.",
                            field: "extendsRequestId");
                    }
                }

                positionId = extended.PositionId;
                templateId = extended.TemplateId;
                extendedApprovedTemporary = extended.Kind == RequestKind.Temporary
                    && extended.Status == RequestStatus.Approved;
                extendedEnd = extended.TemporaryEndDate;
                targetStartDate = extended.TemporaryEndDate?.AddDays(1);
                break;

            default:
                var leaving = command.TerminatesEmployeeId is { } employeeId && employeeId != Guid.Empty
                    ? await employees.FindAsync(employeeId, cancellationToken)
                    : null;

                if (leaving is null)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed,
                        "The employee who leaves does not exist.",
                        field: "terminatesEmployeeId");
                }

                positionId = leaving.PositionId;
                terminatedActive = leaving.Status == EmployeeStatus.Active;
                targetStartDate = command.TerminationDate;

                if (templateId == Guid.Empty)
                {
                    var activeTemplates = await templates.ListActiveAsync(cancellationToken);
                    templateId = activeTemplates
                        .FirstOrDefault(candidate => candidate.PositionId == positionId)?.Id
                        ?? throw new DomainException(
                            ErrorCodes.ValidationFailed,
                            "The position has no active template to cite.",
                            field: "templateId");
                }

                break;
        }

        var position = await positions.FindAsync(positionId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The position does not exist.", field: "positionId");

        // An extension and a termination read a seat that may have been retired after the hire; they
        // do not open it again, so the active check belongs to the kinds that start a search.
        if (!position.Active && kind is RequestKind.New or RequestKind.Replacement or RequestKind.Temporary)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The position is retired; a request cannot open it.",
                field: "positionId");
        }

        if (allowed is not null)
        {
            var unit = await units.FindAsync(position.UnitId, cancellationToken);

            if (unit?.OrganizationId is not { } organizationId || !allowed.Contains(organizationId))
            {
                throw new DomainException(ErrorCodes.NotFound, "The position does not exist.", field: "positionId");
            }
        }

        var template = await templates.FindAsync(templateId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The job template does not exist.", field: "templateId");

        if (!template.Active && kind is RequestKind.New or RequestKind.Replacement or RequestKind.Temporary)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The job template is retired; a request cites an active version.",
                field: "templateId");
        }

        if (template.PositionId != position.Id)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The job template belongs to another position.",
                field: "templateId");
        }

        if (command.OnBehalfOfEmployeeId is { } behalf)
        {
            var target = await employees.FindAsync(behalf, cancellationToken)
                ?? throw new DomainException(
                    ErrorCodes.NotFound,
                    "The employee this request is raised for does not exist.",
                    field: "onBehalfOfEmployeeId");

            await EnsureAboveAsync(actor, target, cancellationToken);
        }

        var request = new HeadcountRequest { TenantId = tenantId, RequesterId = actor.Id };

        request.Capture(
            command.Headcount ?? 1,
            command.Justification,
            command.BudgetMonthly ?? 0m,
            command.FundingSource,
            targetStartDate);

        switch (kind)
        {
            case RequestKind.New:
                request.PlanAsNew();
                break;

            case RequestKind.Replacement:
                request.PlanAsReplacement(command.ReplacesEmployeeId);
                break;

            case RequestKind.Temporary:
                request.PlanAsTemporary(command.TargetStartDate, command.TemporaryEndDate);
                break;

            case RequestKind.Extension:
                request.PlanAsExtension(
                    command.ExtendsRequestId,
                    extendedApprovedTemporary,
                    extendedEnd,
                    command.TemporaryEndDate);
                break;

            default:
                request.PlanAsTermination(
                    command.TerminatesEmployeeId,
                    terminatedActive,
                    command.TerminationDate,
                    ParseTerminationKind(command.TerminationKind));
                break;
        }

        request.FillPosition(position.Id, position.UnitId, template.Id);
        request.RequestOnBehalfOf(command.OnBehalfOfEmployeeId);

        return await requests.AddAsync(request, cancellationToken);
    }

    /// <summary>The word is read here and not by the serializer, so a typo answers with a code.</summary>
    private static RequestKind ParseKind(string? kind) => (kind ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "new" => RequestKind.New,
        "replacement" => RequestKind.Replacement,
        "temporary" => RequestKind.Temporary,
        "extension" => RequestKind.Extension,
        "termination" => RequestKind.Termination,
        _ => throw new DomainException(
            ErrorCodes.ValidationFailed,
            "A request is 'new', 'replacement', 'temporary', 'extension' or 'termination'.",
            field: "kind"),
    };

    private static TerminationKind? ParseTerminationKind(string? kind)
    {
        if (string.IsNullOrWhiteSpace(kind))
        {
            return null;
        }

        return kind.Trim().ToLowerInvariant() switch
        {
            "voluntary" => TerminationKind.Voluntary,
            "involuntary" => TerminationKind.Involuntary,
            _ => throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The termination kind is 'voluntary' or 'involuntary'.",
                field: "terminationKind"),
        };
    }

    /// <summary>
    /// ORG-09. Asking for somebody means being above them: the signed-in account must be on the
    /// roster, and the roster must place it somewhere in the target's reporting line. The link
    /// between an account and an employee is the work email, which is the only one the schema has.
    ///
    /// The walk starts at the target even when the target has already left, because asking for a
    /// replacement in one's own team is exactly the case this rule exists for.
    /// </summary>
    private async Task EnsureAboveAsync(SessionUser actor, Employee target, CancellationToken cancellationToken)
    {
        var roster = await employees.ListAsync(null, null, EmployeeStatus.Active, cancellationToken);
        var byId = roster
            .Append(target)
            .GroupBy(employee => employee.Id)
            .ToDictionary(group => group.Key, group => group.First());

        var requester = roster.FirstOrDefault(employee =>
            string.Equals(employee.WorkEmail, actor.Email, StringComparison.OrdinalIgnoreCase));

        if (requester is null)
        {
            throw new DomainException(
                ErrorCodes.NotInReportingChain,
                "The account signed in is not on the roster, so it is above nobody.",
                field: "onBehalfOfEmployeeId");
        }

        var positionsById = (await positions.ListAsync(null, cancellationToken))
            .ToDictionary(position => position.Id);

        var chain = ReportingLine.ChainOf(target, byId, positionsById, ReportingLine.HoldersByPosition(roster));

        if (!chain.Any(employee => employee.Id == requester.Id))
        {
            throw new DomainException(
                ErrorCodes.NotInReportingChain,
                "A request can only be raised on behalf of somebody who reports, directly or indirectly, to the account signed in.",
                field: "onBehalfOfEmployeeId");
        }
    }
}

/// <summary>
/// REQ-04. Submitting is what makes a draft official, so it is also where the completeness of the
/// request is judged: a justification that got shorter, a budget that never arrived and a template
/// that was retired in the meantime are all <c>REQUEST_INCOMPLETE</c>, and the request stays a
/// draft with nothing frozen.
/// </summary>
public sealed class SubmitRequestHandler(
    IRequestDirectory requests,
    RequestSendService sender,
    IClock clock)
{
    public async Task<RequestView> HandleAsync(
        Guid id, DateTimeOffset? sendAt, CancellationToken cancellationToken)
    {
        var request = await requests.FindAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The request does not exist.");

        if (sendAt is { } scheduled)
        {
            await sender.EnsureCompleteAsync(request, cancellationToken);
            request.Schedule(scheduled, clock.UtcNow);
            return await requests.ScheduleAsync(request, cancellationToken);
        }

        return await sender.SendAsync(request, sentAt: null, cancellationToken);
    }
}

/// <summary>
/// V2-048. The one path that sends a request, shared by the submit route and the scheduled job: the
/// completeness is checked, the state moves, the automatic level records itself and the notice goes
/// to the first level a person holds. A scheduled send stamps the instant it left.
/// </summary>
public sealed class RequestSendService(
    IRequestDirectory requests,
    ITemplateDirectory templates,
    ApprovalChainResolver chain,
    IUserDirectory users)
{
    public async Task EnsureCompleteAsync(HeadcountRequest request, CancellationToken cancellationToken)
    {
        if (request.Justification.Trim().Length < HeadcountRequest.MinimumJustificationLength)
        {
            throw new DomainException(
                ErrorCodes.RequestIncomplete,
                $"The justification needs at least {HeadcountRequest.MinimumJustificationLength} characters before submitting.",
                field: "justification");
        }

        if (request.BudgetMonthly <= 0m)
        {
            throw new DomainException(
                ErrorCodes.RequestIncomplete,
                "The monthly budget is missing.",
                field: "budgetMonthly");
        }

        var template = await templates.FindAsync(request.TemplateId, cancellationToken);
        if (template is null)
        {
            throw new DomainException(
                ErrorCodes.RequestIncomplete,
                "The job template this request cites does not exist.",
                field: "templateId");
        }

        if (!template.Active)
        {
            throw new DomainException(
                ErrorCodes.RequestIncomplete,
                "The job template is retired; submit against an active version.",
                field: "templateId");
        }
    }

    public async Task<RequestView> SendAsync(
        HeadcountRequest request, DateTimeOffset? sentAt, CancellationToken cancellationToken)
    {
        await EnsureCompleteAsync(request, cancellationToken);

        request.Submit();
        request.SentAt = sentAt;

        var expected = await chain.ResolveAsync(request, cancellationToken);
        var first = expected[0];
        RequestApproval? automatic = null;

        if (first.Basis == "automatic")
        {
            // V2-044. Nobody holds the first level, so it approves itself: the trail records the
            // level with no actor and the request moves on without waiting for a person.
            request.RecordApproval(first.Level, expected.Max(candidate => candidate.Level));
            automatic = new RequestApproval
            {
                TenantId = request.TenantId,
                RequestId = request.Id,
                Round = request.ApprovalRound,
                Level = first.Level,
                Decision = ApprovalDecision.Approved,
                ActorId = null,
                RoleAtDecision = "automatic",
            };
        }

        var next = expected.First(candidate => candidate.Level > (automatic?.Level ?? 0));
        var notifications = await RequestNotices.ForLevelAsync(
            request.Id, next, RequestNotices.Submitted, users, cancellationToken);

        return await requests.SubmitAsync(request, automatic, notifications, cancellationToken);
    }
}

/// <summary>V2-047. Cancelling the schedule leaves the request as a plain draft.</summary>
public sealed class CancelScheduleHandler(IRequestDirectory requests)
{
    public async Task<RequestView> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var request = await requests.FindAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The request does not exist.");

        request.CancelSchedule();
        return await requests.CancelScheduleAsync(request, cancellationToken);
    }
}

/// <summary>
/// REQ-05 and REQ-08. The order is checked before the actor, because "the second level cannot
/// decide yet" is true regardless of who is asking — and because answering "forbidden" first would
/// tell a stranger that the request exists and is waiting.
///
/// The administrator does not pass here. Every other route lets one through on purpose, but an
/// approval names the person the flow chose, and an approval from somebody else is evidence of a
/// decision nobody made.
/// </summary>
public sealed class DecideRequestHandler(
    IRequestDirectory requests,
    ApprovalChainResolver chain,
    IUserDirectory users,
    IVacancyDirectory vacancies)
{
    public async Task<RequestDetail> HandleAsync(
        SessionUser actor, DecideRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await requests.FindAsync(command.Id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The request does not exist.");

        var approvals = await requests.ApprovalsAsync(request.Id, cancellationToken);
        var expected = await chain.ResolveAsync(request, cancellationToken);

        var level = command.Level
            ?? throw new DomainException(ErrorCodes.ValidationFailed, "A decision names its level.", field: "level");

        if (level < 1)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The level starts at one.", field: "level");
        }

        if (request.Status != RequestStatus.PendingApproval)
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                $"Only a pending request can be decided; this one is {HeadcountRequest.WordOf(request.Status)}.",
                field: "status");
        }

        var waitingFor = expected.SingleOrDefault(candidate => candidate.Level == level)
            ?? throw new DomainException(
                ErrorCodes.ApprovalOutOfOrder,
                $"The chain has no level {level}.",
                field: "level");

        var finalLevel = expected.Max(candidate => candidate.Level);

        var decided = approvals
            .Where(approval => approval.Round == request.ApprovalRound)
            .Select(approval => approval.Level)
            .ToHashSet();

        var missingBelow = Enumerable.Range(1, level - 1)
            .Select(previous => (short)previous)
            .FirstOrDefault(previous => !decided.Contains(previous));

        if (missingBelow > 0)
        {
            throw new DomainException(
                ErrorCodes.ApprovalOutOfOrder,
                $"The levels decide in order; level {missingBelow} has not decided this round.",
                field: "level");
        }

        if (decided.Contains(level))
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                $"Level {level} already decided this round.",
                field: "level");
        }

        var basis = ApprovalBasis.For(actor, waitingFor)
            ?? throw new DomainException(
                ErrorCodes.Forbidden,
                $"This level decides {waitingFor.Name}; the account signed in is not that person.",
                field: "actor");

        var decision = ParseDecision(command.Decision);

        var approval = new RequestApproval
        {
            TenantId = request.TenantId,
            RequestId = request.Id,
            Round = request.ApprovalRound,
            Level = level,
            Decision = decision,
            ActorId = actor.Id,
            RoleAtDecision = basis,
        };

        if (decision == ApprovalDecision.Approved)
        {
            request.RecordApproval(level, finalLevel);
        }
        else
        {
            request.RecordRejection(command.Reason);
            approval.Reason = (command.Reason ?? string.Empty).Trim();
        }

        var notifications = await NoticesForAsync(request, level, finalLevel, expected, decision, cancellationToken);

        await requests.DecideAsync(request, approval, notifications, cancellationToken);

        return new RequestDetail(
            RequestView.From(request),
            await requests.ApprovalsAsync(request.Id, cancellationToken),
            await chain.ResolveAsync(request, cancellationToken),
            await chain.OnBehalfOfAsync(request, cancellationToken),
            await RequesterNameAsync(request, cancellationToken),
            (await vacancies.FindByRequestAsync(request.Id, cancellationToken))?.Id);
    }

    private async Task<string?> RequesterNameAsync(HeadcountRequest request, CancellationToken cancellationToken) =>
        (await users.FindAsync(request.RequesterId, cancellationToken))?.Account.FullName;

    /// <summary>
    /// A middle approval hands the request to the next level; the last approval and a rejection both
    /// return it to the person who asked, because those are the two answers they are waiting for.
    /// </summary>
    private async Task<IReadOnlyList<RequestNotification>> NoticesForAsync(
        HeadcountRequest request,
        short level,
        short finalLevel,
        IReadOnlyList<ExpectedApprover> chain,
        ApprovalDecision decision,
        CancellationToken cancellationToken)
    {
        if (decision == ApprovalDecision.Approved && level < finalLevel)
        {
            var next = chain.Single(candidate => candidate.Level == level + 1);

            return await RequestNotices.ForLevelAsync(
                request.Id, next, RequestNotices.Approved, users, cancellationToken);
        }

        var template = decision == ApprovalDecision.Rejected ? RequestNotices.Rejected : RequestNotices.Approved;

        return await RequestNotices.ForRequesterAsync(
            request.Id, request.RequesterId, template, users, cancellationToken);
    }

    private static ApprovalDecision ParseDecision(string? decision) =>
        (decision ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "approved" => ApprovalDecision.Approved,
            "rejected" => ApprovalDecision.Rejected,
            _ => throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A decision is 'approved' or 'rejected'.",
                field: "decision"),
        };
}

/// <summary>
/// REQ-07. The requester withdraws their own request and the administrator withdraws anybody's; a
/// recruiter who did not raise it cannot, because cancelling somebody else's ask erases their
/// argument from the record.
/// </summary>
public sealed class CancelRequestHandler(IRequestDirectory requests, IVacancyDirectory vacancies)
{
    public async Task<RequestView> HandleAsync(
        SessionUser actor, CancelRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await requests.FindAsync(command.Id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The request does not exist.");

        if (request.RequesterId != actor.Id && !actor.Roles.Contains(RoleKeys.Administrator))
        {
            throw new DomainException(
                ErrorCodes.Forbidden,
                "Only the requester or an administrator cancels this request.",
                field: "actor");
        }

        var reason = (command.Reason ?? string.Empty).Trim();

        // REQ-07, finally with its fact: the vacancy table exists now, so "a request with a vacancy
        // cannot be cancelled" is a lookup and not a promise the use case could not keep.
        var hasVacancy = await vacancies.FindByRequestAsync(request.Id, cancellationToken) is not null;

        request.Cancel(reason, hasVacancy);

        return await requests.CancelAsync(request, reason, cancellationToken);
    }
}

public sealed class GetRequestHandler(
    IRequestDirectory requests,
    ApprovalChainResolver chain,
    IUserDirectory users,
    IVacancyDirectory vacancies,
    IUnitDirectory units,
    OrganizationScopeContext visible)
{
    public async Task<RequestDetail> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var request = await requests.FindAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The request does not exist.");

        var allowed = await visible.AllowedAsync(cancellationToken);

        if (allowed is not null)
        {
            var unit = await units.FindAsync(request.UnitId, cancellationToken);

            if (unit?.OrganizationId is not { } organizationId || !allowed.Contains(organizationId))
            {
                throw new DomainException(ErrorCodes.NotFound, "The request does not exist.");
            }
        }

        return new RequestDetail(
            RequestView.From(request),
            await requests.ApprovalsAsync(id, cancellationToken),
            await chain.ResolveAsync(request, cancellationToken),
            await chain.OnBehalfOfAsync(request, cancellationToken),
            (await users.FindAsync(request.RequesterId, cancellationToken))?.Account.FullName,
            (await vacancies.FindByRequestAsync(id, cancellationToken))?.Id);
    }
}

/// <summary>
/// The list and the inbox in one call. For a pending request it says which level is next and who
/// that is, and whether the account reading it is that person — so the tray filters what it offers
/// with the same rule the decision applies, and cannot offer a decision that would be refused.
/// </summary>
public sealed class ListRequestsHandler(
    IRequestDirectory requests,
    ApprovalChainResolver chain,
    OrganizationScopeContext visible)
{
    public async Task<IReadOnlyList<RequestListItem>> HandleAsync(
        SessionUser actor, string? status, bool awaitingMe, int skip, int take, Guid? cursor,
        CancellationToken cancellationToken)
    {
        if (cursor is not null && skip > 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "Use either cursor or skip, not both.", "cursor");
        }

        var allowed = await visible.AllowedAsync(cancellationToken);
        var limit = Math.Clamp(take, 1, 200);

        if (awaitingMe)
        {
            var pending = await requests.ListPendingVisibleAsync(allowed, cancellationToken);
            var mapped = await MapAsync(actor, pending, cancellationToken);
            var decidable = mapped.Where(item => item.CanDecide).ToList();

            if (cursor is { } cursorId)
            {
                var index = decidable.FindIndex(item => item.Request.Id == cursorId);

                if (index < 0)
                {
                    throw new DomainException(
                        ErrorCodes.ValidationFailed,
                        "The cursor is not a request waiting for this account.",
                        "cursor");
                }

                decidable = decidable[(index + 1)..];
            }
            else if (skip > 0)
            {
                decidable = decidable.Skip(skip).ToList();
            }

            return decidable.Take(limit).ToList();
        }

        var all = await requests.ListVisibleAsync(
            ParseStatus(status), allowed, cancellationToken, Math.Max(0, skip), limit, cursor);

        return await MapAsync(actor, all, cancellationToken);
    }

    /// <summary>
    /// The same counts the inbox prints, without loading the page: the size of the visible list and
    /// the pending requests whose next level this account can decide. The inbox reads the same
    /// pending set, so the tab number and the rows behind it cannot disagree.
    /// </summary>
    public async Task<RequestSummary> SummaryAsync(
        SessionUser actor, CancellationToken cancellationToken)
    {
        var allowed = await visible.AllowedAsync(cancellationToken);
        var all = await requests.CountVisibleAsync(null, allowed, cancellationToken);
        var pending = await requests.ListPendingVisibleAsync(allowed, cancellationToken);

        if (pending.Count == 0)
        {
            return new RequestSummary(all, 0);
        }

        var mapped = await MapAsync(actor, pending, cancellationToken);

        return new RequestSummary(all, mapped.Count(item => item.CanDecide));
    }

    private async Task<IReadOnlyList<RequestListItem>> MapAsync(
        SessionUser actor,
        IReadOnlyList<HeadcountRequest> page,
        CancellationToken cancellationToken)
    {
        var pending = page
            .Where(request => request.Status == RequestStatus.PendingApproval)
            .ToList();

        // One trail query and one chain resolution for the whole page, not one per pending
        // request. Both are read-only dictionaries by request id.
        IReadOnlyDictionary<Guid, IReadOnlyList<ApprovalView>> approvalsByRequest = pending.Count == 0
            ? new Dictionary<Guid, IReadOnlyList<ApprovalView>>()
            : await requests.ApprovalsForAsync(
                pending.Select(request => request.Id).ToList(), cancellationToken);

        IReadOnlyDictionary<Guid, IReadOnlyList<ExpectedApprover>> chains = pending.Count == 0
            ? new Dictionary<Guid, IReadOnlyList<ExpectedApprover>>()
            : await chain.ResolveManyAsync(pending, cancellationToken);

        var items = new List<RequestListItem>(page.Count);

        foreach (var request in page)
        {
            if (request.Status != RequestStatus.PendingApproval)
            {
                items.Add(new RequestListItem(RequestView.From(request), null, null, false));
                continue;
            }

            var waitingFor = WaitingFor(
                request,
                approvalsByRequest.GetValueOrDefault(request.Id),
                chains[request.Id]);

            items.Add(new RequestListItem(
                RequestView.From(request),
                waitingFor.Level,
                waitingFor,
                ApprovalBasis.For(actor, waitingFor) is not null));
        }

        return items;
    }

    private static ExpectedApprover WaitingFor(
        HeadcountRequest request,
        IReadOnlyList<ApprovalView>? approvals,
        IReadOnlyList<ExpectedApprover> chain)
    {
        HashSet<short> decided = approvals is not null
            ? approvals
                .Where(approval => approval.Round == request.ApprovalRound)
                .Select(approval => approval.Level)
                .ToHashSet()
            : new HashSet<short>();

        return chain
            .Where(candidate => !decided.Contains(candidate.Level))
            .OrderBy(candidate => candidate.Level)
            .FirstOrDefault() ?? chain[^1];
    }

    private static RequestStatus? ParseStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        try
        {
            return HeadcountRequest.StatusFrom(status.Trim().ToLowerInvariant());
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The status filter is one of the request states.",
                field: "status");
        }
    }
}
