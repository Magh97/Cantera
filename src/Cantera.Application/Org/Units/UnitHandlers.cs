using Cantera.Application.Abstractions;
using Cantera.Application.Org;
using Cantera.Application.Primitives;
using Cantera.Domain.Common;
using Cantera.Domain.Org;

namespace Cantera.Application.Org.Units;

public sealed record CreateUnitCommand(string? Code, string? Name, Guid? ParentId);

/// <summary>
/// ORG-01. A unit is created under an existing parent or at the root; the parent has to
/// exist in this tenant, which row-level security already guarantees by returning nothing.
/// </summary>
public sealed class CreateUnitHandler(IUnitDirectory units, ICurrentTenant currentTenant)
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

        var saved = await units.AddAsync(unit, cancellationToken);

        return UnitView.From(saved);
    }
}

public sealed record UpdateUnitCommand(
    Guid Id,
    Patch<string> Code,
    Patch<string> Name,
    Patch<Guid?> ParentId,
    Patch<bool> Active);

/// <summary>
/// ORG-01 and ORG-05. Rename, reparent or retire a unit. Reparenting asks the store whether
/// the new parent is a descendant first, because the answer is a walk over rows and a walk is
/// what a cycle is.
/// </summary>
public sealed class UpdateUnitHandler(IUnitDirectory units)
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

        await units.UpdateAsync(unit, cancellationToken);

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



