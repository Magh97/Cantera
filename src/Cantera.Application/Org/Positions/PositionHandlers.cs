using Cantera.Application.Abstractions;
using Cantera.Application.Org;
using Cantera.Application.Org.Employees;
using Cantera.Application.Primitives;
using Cantera.Domain.Common;
using Cantera.Domain.Org;

namespace Cantera.Application.Org.Positions;

public sealed record CreatePositionCommand(
    string? Code,
    string? Title,
    Guid UnitId,
    Guid? ParentPositionId,
    bool? SingleHeadcount);

/// <summary>
/// ORG-02 and ORG-03. A position belongs to a unit and may start a line or continue one.
/// The unit and the parent are resolved in this tenant, so a code from another tenant is a
/// not-found and never a link across the boundary.
/// </summary>
public sealed class CreatePositionHandler(
    IPositionDirectory positions,
    IUnitDirectory units,
    ICurrentTenant currentTenant)
{
    public async Task<PositionView> HandleAsync(CreatePositionCommand command, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A position is created inside a tenant; none is bound.");

        var unit = await units.FindAsync(command.UnitId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The unit does not exist.", field: "unitId");

        if (!unit.Active)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The unit is retired; a new position cannot be created under it.", field: "unitId");
        }

        var position = new Position
        {
            TenantId = tenantId,
            UnitId = command.UnitId,
            SingleHeadcount = command.SingleHeadcount ?? true,
            ParentPositionId = command.ParentPositionId,
        };
        position.Rename(command.Code ?? string.Empty, command.Title ?? string.Empty);

        if (command.ParentPositionId is { } parentId && await positions.FindAsync(parentId, cancellationToken) is null)
        {
            throw new DomainException(ErrorCodes.NotFound, "The parent position does not exist.", field: "parentPositionId");
        }

        var saved = await positions.AddAsync(position, cancellationToken);

        return PositionView.From(saved);
    }
}

public sealed record UpdatePositionCommand(
    Guid Id,
    Patch<string> Code,
    Patch<string> Title,
    Patch<Guid> UnitId,
    Patch<Guid?> ParentPositionId,
    Patch<bool> SingleHeadcount,
    Patch<bool> Active);

/// <summary>
/// ORG-05, the rule with teeth: a position cannot report to itself or to a descendant. The
/// line is checked before the change is applied, so a refused move leaves it exactly as it was.
/// </summary>
public sealed class UpdatePositionHandler(IPositionDirectory positions, IUnitDirectory units)
{
    public async Task<PositionView> HandleAsync(UpdatePositionCommand command, CancellationToken cancellationToken)
    {
        var position = await positions.FindAsync(command.Id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The position does not exist.");

        if (command.Code.IsSet || command.Title.IsSet)
        {
            position.Rename(
                command.Code.IsSet ? command.Code.Value : position.Code,
                command.Title.IsSet ? command.Title.Value : position.Title);
        }

        if (command.UnitId.IsSet)
        {
            if (await units.FindAsync(command.UnitId.Value, cancellationToken) is null)
            {
                throw new DomainException(ErrorCodes.NotFound, "The unit does not exist.", field: "unitId");
            }

            position.MoveToUnit(command.UnitId.Value);
        }

        if (command.ParentPositionId.IsSet)
        {
            var newParent = command.ParentPositionId.Value;

            if (newParent is { } parentId)
            {
                if (await positions.FindAsync(parentId, cancellationToken) is null)
                {
                    throw new DomainException(ErrorCodes.NotFound, "The parent position does not exist.", field: "parentPositionId");
                }

                if (await positions.WouldCreateCycleAsync(position.Id, parentId, cancellationToken))
                {
                    throw new DomainException(ErrorCodes.OrgCycle, "The new parent is a descendant of this position.");
                }
            }

            position.MoveTo(newParent);
        }

        if (command.SingleHeadcount.IsSet)
        {
            position.SetSingleHeadcount(command.SingleHeadcount.Value);
        }

        if (command.Active.IsSet)
        {
            if (command.Active.Value)
            {
                position.Activate();
            }
            else
            {
                position.Deactivate();
            }
        }

        await positions.UpdateAsync(position, cancellationToken);

        return PositionView.From(position);
    }
}

public sealed class ListPositionsHandler(IPositionDirectory positions, IEmployeeDirectory employees)
{
    public async Task<IReadOnlyList<PositionView>> HandleAsync(bool? active, CancellationToken cancellationToken)
    {
        var all = await positions.ListAsync(active, cancellationToken);
        var holders = ReportingLine.HoldersByPosition(
            await employees.ListAsync(null, null, EmployeeStatus.Active, cancellationToken));

        return all
            .Select(position => PositionView.From(position) with { Manager = ReportingLine.ManagerOf(position, holders) })
            .ToList();
    }
}



