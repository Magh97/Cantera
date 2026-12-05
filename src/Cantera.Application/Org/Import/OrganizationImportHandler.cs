using Cantera.Application.Abstractions;
using Cantera.Application.Org.Organizations;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;

namespace Cantera.Application.Org.Import;

public sealed record OrganizationImportRowResult(
    int Line,
    string Sheet,
    string Key,
    string Status,
    string? Code,
    string? Message,
    string? Detail = null);

public sealed record OrganizationImportResult(
    bool Preview,
    bool Applied,
    int Created,
    int Updated,
    int Invited,
    int Rejected,
    IReadOnlyList<OrganizationImportRowResult> Rows);

/// <summary>
/// V2-004. The storage side of one organization import. Validation happens before any write, so a
/// file with one bad row leaves the organization untouched; the preview runs the same validation
/// and the same counts without persisting.
/// </summary>
public interface IOrganizationImporter
{
    Task<OrganizationImportResult> ImportAsync(
        Guid organizationId,
        OrganizationImportPlan plan,
        bool preview,
        CancellationToken cancellationToken);
}

/// <summary>
/// V2-004. The guard around the workbook: the organization must be inside the caller's scope, the
/// file has a ceiling, and the parser refuses a sheet with a missing header before the importer
/// sees a row.
/// </summary>
public sealed class OrganizationImportHandler(
    IOrganizationImporter importer,
    IOrganizationScope organizations,
    IAuditContext audit)
{
    public const int MaximumRows = 5_000;

    public async Task<OrganizationImportResult> HandleAsync(
        Guid organizationId,
        Stream content,
        bool preview,
        CancellationToken cancellationToken)
    {
        var actorId = audit.ActorId
            ?? throw new DomainException(ErrorCodes.Forbidden, "An import belongs to an account with a session.");

        var isAdministrator = audit.ActorRole?
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Contains(RoleKeys.Administrator, StringComparer.Ordinal) == true;

        if (!await organizations.CanAccessAsync(actorId, organizationId, isAdministrator, cancellationToken))
        {
            throw new DomainException(
                ErrorCodes.Forbidden,
                "The organization is outside your scope.",
                field: "organizationId");
        }

        var plan = OrganizationImportWorkbook.Parse(content);
        var rows = plan.Units.Count + plan.Positions.Count + plan.Employees.Count;

        if (rows > MaximumRows)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The file has {rows} rows; the limit is {MaximumRows}. Split it and import in parts.",
                field: "file");
        }

        return await importer.ImportAsync(organizationId, plan, preview, cancellationToken);
    }
}
