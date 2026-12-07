namespace Cantera.Domain.Iam;

/// <summary>
/// The fixed roles of IAM-03 and V2-006. The key is the stored identifier and the code that
/// guards an endpoint read; the name is what the interface shows, in Spanish.
/// </summary>
public static class RoleKeys
{
    public const string Requester = "requester";
    public const string Recruiter = "recruiter";
    public const string Approver = "approver";
    public const string Direction = "direction";
    public const string Administrator = "administrator";
    public const string RhManager = "rh_manager";
    public const string Client = "client";
}
