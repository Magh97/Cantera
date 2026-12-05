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

    public void AssignOrganization(Guid? organizationId) => OrganizationId = organizationId;

    public void SetKind(string? kind)
    {
        var value = string.IsNullOrWhiteSpace(kind) ? OrgUnitKinds.Department : kind.Trim();

        if (!OrgUnitKinds.All.Contains(value))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The unit kind is direction, management, department or area.",
                field: "kind");
        }

        Kind = value;
    }

    public void DesignateManager(Guid? employeeId) => ManagerEmployeeId = employeeId;
}
