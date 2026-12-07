using Cantera.Domain.Iam;

namespace Cantera.Application.Iam;

/// <summary>
/// The seed every tenant is born with (SCHEMA.md section 6). It lives in the application
/// because it is data, not schema: the installer writes it and a reset can rewrite it
/// without touching the database definition.
/// </summary>
public static class RoleCatalog
{
    public static readonly IReadOnlyList<(string Key, string Name)> FixedRoles =
    [
        (RoleKeys.Requester, "Solicitante"),
        (RoleKeys.Recruiter, "Reclutador"),
        (RoleKeys.Approver, "Aprobador"),
        (RoleKeys.Direction, "Dirección"),
        (RoleKeys.Administrator, "Administrador"),
        (RoleKeys.RhManager, "Gerente de RH"),
        (RoleKeys.Client, "Cliente"),
    ];
}
