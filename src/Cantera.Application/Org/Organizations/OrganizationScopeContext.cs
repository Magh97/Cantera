using Cantera.Application.Abstractions;
using Cantera.Domain.Iam;

namespace Cantera.Application.Org.Organizations;

/// <summary>
/// V2-009. The organizations the current request may read or write: null means every organization
/// of the tenant (an administrator), a set means only those memberships. A request handler asks
/// once and passes the answer to the query.
/// </summary>
public sealed class OrganizationScopeContext(
    IAuditContext audit,
    IOrganizationScope organizations)
{
    private IReadOnlySet<Guid>? _allowed;
    private bool _resolved;

    public async Task<IReadOnlySet<Guid>?> AllowedAsync(CancellationToken cancellationToken)
    {
        if (_resolved)
        {
            return _allowed;
        }

        _resolved = true;

        if (audit.ActorId is not { } actor)
        {
            _allowed = new HashSet<Guid>();
            return _allowed;
        }

        var isAdministrator = audit.ActorRole?
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Contains(RoleKeys.Administrator, StringComparer.Ordinal) == true;

        if (isAdministrator)
        {
            return null;
        }

        var rows = await organizations.ListAsync(actor, isAdministrator: false, cancellationToken);

        // Legacy accounts created before V2 have no membership; treating them as tenant-wide keeps
        // the 1.x screens working. A client user is scoped as soon as the import or the users
        // screen gives it a membership.
        if (rows.Count == 0)
        {
            return null;
        }

        _allowed = rows.Select(row => row.Id).ToHashSet();
        return _allowed;
    }
}
