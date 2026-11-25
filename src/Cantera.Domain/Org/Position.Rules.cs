using Cantera.Domain.Common;

namespace Cantera.Domain.Org;

/// <summary>
/// The rules a position can enforce without asking the database: it has a title and a code,
/// it cannot be its own parent, and a position that stops being active keeps its identifiers
/// so the people and requests that pointed at it keep pointing somewhere.
/// </summary>
public sealed partial class Position
{
    public void Rename(string code, string title)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(title))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The position needs a code and a title.", field: "code");
        }

        Code = code.Trim();
        Title = title.Trim();
    }

    public void MoveTo(Guid? parentPositionId)
    {
        if (parentPositionId == Id)
        {
            throw new DomainException(ErrorCodes.OrgCycle, "A position cannot report to itself.");
        }

        ParentPositionId = parentPositionId;
    }

    public void SetSingleHeadcount(bool singleHeadcount) => SingleHeadcount = singleHeadcount;

    public void MoveToUnit(Guid unitId)
    {
        if (unitId == Guid.Empty)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "A position belongs to a unit.", field: "unitId");
        }

        UnitId = unitId;
    }

    public void Deactivate() => Active = false;

    public void Activate() => Active = true;
}
