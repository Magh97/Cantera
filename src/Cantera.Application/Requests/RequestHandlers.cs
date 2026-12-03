using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Templates;
using Cantera.Application.Org;
using Cantera.Application.Org.Employees;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Domain.Requests;

namespace Cantera.Application.Requests;

public sealed record RequestView(
    Guid Id,
    RequestKind Kind,
    RequestStatus Status,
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
    short ApprovalRound,
    Guid RequesterId)
{
    public static RequestView From(HeadcountRequest request) => new(
        request.Id,
        request.Kind,
        request.Status,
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
        request.ApprovalRound,
        request.RequesterId);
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
    Guid? OnBehalfOfEmployeeId);

public interface IRequestDirectory
{
    Task<RequestView> AddAsync(HeadcountRequest request, CancellationToken cancellationToken);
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
    ICurrentTenant currentTenant)
{
    public async Task<RequestView> HandleAsync(
        Guid requesterId, CreateRequestCommand command, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A request is raised inside a tenant; none is bound.");

        var kind = ParseKind(command.Kind);

        Guid positionId;
        DateOnly? targetStartDate;

        if (kind == RequestKind.New)
        {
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
            targetStartDate = command.TargetStartDate;
        }
        else
        {
            var employee = command.ReplacesEmployeeId is { } id && id != Guid.Empty
                ? await employees.FindAsync(id, cancellationToken)
                : null;

            if (employee is null)
            {
                throw new DomainException(
                    ErrorCodes.ReplacementEmployeeRequired,
                    "A replacement names an employee of this tenant who has left.",
                    field: "replacesEmployeeId");
            }

            if (employee.Status != EmployeeStatus.Terminated)
            {
                throw new DomainException(
                    ErrorCodes.ReplacementEmployeeRequired,
                    "That employee is still on the roster; a replacement needs somebody who has left.",
                    field: "replacesEmployeeId");
            }

            if (command.PositionId is { } asked && asked != employee.PositionId)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "A replacement inherits the position of the person who left.",
                    field: "positionId");
            }

            positionId = employee.PositionId;
            // ORG-10: the exit date travels with the replacement, so the vacancy it becomes is
            // dated by what happened, not by what somebody typed months later.
            targetStartDate = employee.TerminationDate;
        }

        var position = await positions.FindAsync(positionId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The position does not exist.", field: "positionId");

        if (!position.Active)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The position is retired; a request cannot open it.",
                field: "positionId");
        }

        var template = await templates.FindAsync(command.TemplateId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The job template does not exist.", field: "templateId");

        if (!template.Active)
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

        if (command.OnBehalfOfEmployeeId is { } behalf && await employees.FindAsync(behalf, cancellationToken) is null)
        {
            throw new DomainException(
                ErrorCodes.NotFound,
                "The employee this request is raised for does not exist.",
                field: "onBehalfOfEmployeeId");
        }

        var request = new HeadcountRequest { TenantId = tenantId, RequesterId = requesterId };

        request.Capture(
            command.Headcount ?? 1,
            command.Justification,
            command.BudgetMonthly ?? 0m,
            command.FundingSource,
            targetStartDate);

        if (kind == RequestKind.New)
        {
            request.PlanAsNew();
        }
        else
        {
            request.PlanAsReplacement(command.ReplacesEmployeeId);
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
        _ => throw new DomainException(
            ErrorCodes.ValidationFailed,
            "A request is either 'new' or 'replacement'.",
            field: "kind"),
    };
}
