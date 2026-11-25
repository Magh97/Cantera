using Cantera.Domain.Common;

namespace Cantera.Domain.Org;

public sealed partial class OrgUnit
{
    public void Rename(string code, string name)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The unit needs a code and a name.", field: "code");
        }

        Code = code.Trim();
        Name = name.Trim();
    }

    public void MoveTo(Guid? parentId)
    {
        if (parentId == Id)
        {
            throw new DomainException(ErrorCodes.OrgCycle, "A unit cannot be its own parent.");
        }

        ParentId = parentId;
    }

    public void Deactivate() => Active = false;

    public void Activate() => Active = true;
}
