using Cantera.Api.Security;
using Cantera.Application.Org.Employees;
using Cantera.Application.Primitives;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;

namespace Cantera.Api.Endpoints;

/// <summary>
/// ORG-07. The roster is read by anyone signed in — the chart draws holders — and written by
/// the recruiter and the administrator, which is what an HR-adjacent catalogue deserves.
/// </summary>
public static class EmployeeEndpoints
{
    private sealed record CreateEmployeeRequest(
        string? EmployeeNumber,
        string? FullName,
        string? WorkEmail,
        Guid PositionId,
        Guid? UnitId,
        Guid? ManagerId,
        DateOnly HireDate);

    private sealed record UpdateEmployeeRequest(
        Patch<string> FullName,
        Patch<string?> WorkEmail,
        Patch<Guid> PositionId,
        Patch<Guid?> ManagerId);

    private sealed record TerminateEmployeeRequest(string? Kind, DateOnly Date, string? Reason);

    public static IEndpointRouteBuilder MapEmployeeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/employees").WithTags("Organization");

        group.MapGet("/", async (
                Guid? positionId,
                Guid? unitId,
                string? status,
                ListEmployeesHandler handler,
                CancellationToken cancellationToken) =>
            {
                EmployeeStatus? wanted = null;
                if (!string.IsNullOrWhiteSpace(status))
                {
                    if (!Enum.TryParse<EmployeeStatus>(status, ignoreCase: true, out var parsed))
                    {
                        throw new DomainException(
                            ErrorCodes.ValidationFailed,
                            "The status filter is 'active' or 'terminated'.",
                            field: "status");
                    }

                    wanted = parsed;
                }

                return Results.Ok(await handler.HandleAsync(positionId, unitId, wanted, cancellationToken));
            })
            .WithName("employees.list")
            .WithSummary("List the staff roster with position, unit and status filters")
            .RequireSignedIn();

        group.MapGet("/{id:guid}", async (Guid id, GetEmployeeHandler handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(id, cancellationToken)))
            .WithName("employees.get")
            .WithSummary("Employee with position, manager and history")
            .RequireSignedIn();

        group.MapPost("/", async (CreateEmployeeRequest request, CreateEmployeeHandler handler, CancellationToken cancellationToken) =>
            {
                var employee = await handler.HandleAsync(
                    new CreateEmployeeCommand(
                        request.EmployeeNumber,
                        request.FullName,
                        request.WorkEmail,
                        request.PositionId,
                        request.UnitId,
                        request.ManagerId,
                        request.HireDate),
                    cancellationToken);

                return Results.Created($"/api/v1/employees/{employee.Id}", employee);
            })
            .WithName("employees.create")
            .WithSummary("Add an employee to the roster")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPatch("/{id:guid}", async (
                Guid id,
                UpdateEmployeeRequest request,
                UpdateEmployeeHandler handler,
                CancellationToken cancellationToken) =>
            {
                var employee = await handler.HandleAsync(
                    new UpdateEmployeeCommand(id, request.FullName, request.WorkEmail, request.PositionId, request.ManagerId),
                    cancellationToken);

                return Results.Ok(employee);
            })
            .WithName("employees.update")
            .WithSummary("Update position, unit, manager or contact data")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/{id:guid}/terminate", async (
                Guid id,
                TerminateEmployeeRequest request,
                TerminateEmployeeHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(
                    new TerminateEmployeeCommand(id, request.Kind, request.Date, request.Reason),
                    cancellationToken)))
            .WithName("employees.terminate")
            .WithSummary("Record a voluntary or involuntary termination")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        group.MapPost("/import", async (
                IFormFile? file,
                bool? preview,
                ImportRosterHandler handler,
                CancellationToken cancellationToken) =>
            {
                if (file is null || file.Length == 0)
                {
                    throw new DomainException(ErrorCodes.CsvHeaderInvalid, "The file is empty: it has no header.", field: "file");
                }

                if (file.Length > 10 * 1024 * 1024)
                {
                    throw new DomainException(ErrorCodes.ValidationFailed, "The file is larger than 10 MB.", field: "file");
                }

                using var reader = new StreamReader(file.OpenReadStream(), System.Text.Encoding.UTF8);
                var content = await reader.ReadToEndAsync(cancellationToken);

                return Results.Ok(await handler.HandleAsync(content, preview ?? false, cancellationToken));
            })
            .WithName("employees.import")
            .WithSummary("Import the roster from CSV")
            .DisableAntiforgery()
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }
}
