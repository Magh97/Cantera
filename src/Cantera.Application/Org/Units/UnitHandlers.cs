using Cantera.Application.Abstractions;
using Cantera.Application.Org;
using Cantera.Application.Org.Employees;
using Cantera.Application.Org.Organizations;
using Cantera.Application.Primitives;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;

namespace Cantera.Application.Org.Units;

public sealed record CreateUnitCommand(
    string? Code,
    string? Name,
    Guid? ParentId,
    Guid? OrganizationId,
    string? Kind,
    Guid? ManagerEmployeeId);

/// <summary>
/// ORG-01 and V2-003. A unit is created under an existing parent or at the root; the parent has to
/// exist in this tenant, which row-level security already guarantees by returning nothing. The
/// organization and the lead are optional on legacy rows and validated when they are present.
/// </summary>
public sealed class CreateUnitHandler(
    IUnitDirectory units,
    ICurrentTenant currentTenant,
    IOrganizationScope organizations,
    IEmployeeDirectory employees,
    IAuditContext audit)
{
    public async Task<UnitView> HandleAsync(CreateUnitCommand command, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A unit is created inside a tenant; none is bound.");

        var unit = new OrgUnit { TenantId = tenantId, ParentId = command.ParentId };
        unit.Rename(command.Code ?? string.Empty, command.Name ?? string.Empty);

        if (command.ParentId is { } parentId)
        {
            var parent = await units.FindAsync(parentId, cancellationToken)
                ?? throw new DomainException(ErrorCodes.NotFound, "The parent unit does not exist.", field: "parentId");

            if (!parent.Active)
            {
                throw new DomainException(ErrorCodes.ValidationFailed, "The parent unit is retired; a new unit cannot be created under it.", field: "parentId");
            }
        }

        await UnitLeadRules.EnsureOrganizationAsync(
            organizations, audit, command.OrganizationId, cancellationToken);
        await UnitLeadRules.EnsureManagerAsync(
            employees, command.ManagerEmployeeId, cancellationToken);

        unit.AssignOrganization(command.OrganizationId);
        unit.SetKind(command.Kind);
        unit.DesignateManager(command.ManagerEmployeeId);

        var saved = await units.AddAsync(unit, cancellationToken);

        return UnitView.From(saved);
    }
}

public sealed record UpdateUnitCommand(
    Guid Id,
    Patch<string> Code,
    Patch<string> Name,
    Patch<Guid?> ParentId,
    Patch<bool> Active,
    Patch<Guid?> OrganizationId,
    Patch<string> Kind,
    Patch<Guid?> ManagerEmployeeId);

/// <summary>
/// ORG-01, ORG-05 and V2-003. Rename, reparent, retire or lead a unit. Reparenting asks the store
/// whether the new parent is a descendant first, because the answer is a walk over rows and a walk
/// is what a cycle is.
/// </summary>
public sealed class UpdateUnitHandler(
    IUnitDirectory units,
    IOrganizationScope organizations,
    IEmployeeDirectory employees,
    IAuditContext audit)
{
    public async Task<UnitView> HandleAsync(UpdateUnitCommand command, CancellationToken cancellationToken)
    {
        var unit = await units.FindAsync(command.Id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The unit does not exist.");

        if (command.Code.IsSet || command.Name.IsSet)
        {
            unit.Rename(command.Code.IsSet ? command.Code.Value : unit.Code, command.Name.IsSet ? command.Name.Value : unit.Name);
        }

        if (command.ParentId.IsSet)
        {
            var newParent = command.ParentId.Value;

            if (newParent is { } parentId)
            {
                if (await units.FindAsync(parentId, cancellationToken) is null)
                {
                    throw new DomainException(ErrorCodes.NotFound, "The parent unit does not exist.", field: "parentId");
                }

                if (await units.WouldCreateCycleAsync(unit.Id, parentId, cancellationToken))
                {
                    throw new DomainException(ErrorCodes.OrgCycle, "The new parent is a descendant of this unit.");
                }
            }

            unit.MoveTo(newParent);
        }

        if (command.OrganizationId.IsSet)
        {
            await UnitLeadRules.EnsureOrganizationAsync(
                organizations, audit, command.OrganizationId.Value, cancellationToken);
            unit.AssignOrganization(command.OrganizationId.Value);
        }

        if (command.Kind.IsSet)
        {
            unit.SetKind(command.Kind.Value);
        }

        if (command.ManagerEmployeeId.IsSet)
        {
            await UnitLeadRules.EnsureManagerAsync(
                employees, command.ManagerEmployeeId.Value, cancellationToken);
            unit.DesignateManager(command.ManagerEmployeeId.Value);
        }

        if (command.Active.IsSet)
        {
            if (command.Active.Value)
            {
                unit.Activate();
            }
            else
            {
                unit.Deactivate();
            }
        }

        await units.UpdateAsync(
            unit,
            command.ManagerEmployeeId.IsSet ? "unit lead changed" : null,
            cancellationToken);

        return UnitView.From(unit);
    }
}

public sealed class ListUnitsHandler(IUnitDirectory units)
{
    public async Task<IReadOnlyList<UnitView>> HandleAsync(bool? active, CancellationToken cancellationToken)
    {
        var all = await units.ListAsync(active, cancellationToken);

        return all.Select(UnitView.From).ToList();
    }
}

/// <summary>V2-003. The two references a unit carries are checked before the row is written.</summary>
internal static class UnitLeadRules
{
    public static async Task EnsureOrganizationAsync(
        IOrganizationScope organizations,
        IAuditContext audit,
        Guid? organizationId,
        CancellationToken cancellationToken)
    {
        if (organizationId is not { } id)
        {
            return;
        }

        var actorId = audit.ActorId
            ?? throw new DomainException(ErrorCodes.Forbidden, "A unit belongs to an account with a session.");

        var isAdministrator = audit.ActorRole?
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Contains(RoleKeys.Administrator, StringComparer.Ordinal) == true;

        if (!await organizations.CanAccessAsync(actorId, id, isAdministrator, cancellationToken))
        {
            throw new DomainException(
                ErrorCodes.Forbidden,
                "The organization is outside your scope.",
                field: "organizationId");
        }
    }

    public static async Task EnsureManagerAsync(
        IEmployeeDirectory employees,
        Guid? managerEmployeeId,
        CancellationToken cancellationToken)
    {
        if (managerEmployeeId is not { } id)
        {
            return;
        }

        var manager = await employees.FindAsync(id, cancellationToken)
            ?? throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The unit lead does not exist in this tenant.",
                field: "managerEmployeeId");

        if (manager.Status != EmployeeStatus.Active)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The unit lead is not active.",
                field: "managerEmployeeId");
        }
    }
}



