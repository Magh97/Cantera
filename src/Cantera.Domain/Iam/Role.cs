namespace Cantera.Domain.Iam;

/// <summary>
/// One of the five fixed roles (IAM-03), or a tenant's own role. The set is
/// replaceable per user (IAM-04) and resolved against the endpoint matrix (IAM-05).
/// </summary>
public sealed class Role
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool Fixed { get; set; } = true;
}
