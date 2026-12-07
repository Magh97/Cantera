using Cantera.Domain.Common;
using Cantera.Domain.Offers;

namespace Cantera.Domain.Contracts;

/// <summary>
/// V2-069. The tenant's contract templates: a named body with the contract type, edited by RH and
/// used as the reference when the signed contract is registered. Retiring one keeps the contracts
/// that already name it.
/// </summary>
public sealed class ContractTemplate
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Name { get; set; } = string.Empty;

    public ContractType ContractType { get; set; } = ContractType.Permanent;

    public string Body { get; set; } = string.Empty;

    public bool Active { get; set; } = true;

    public Guid CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public void Rename(string name) => Name = Require(name, 3, 120, "name");

    public void Rewrite(string body) => Body = Require(body, 20, 20000, "body");

    private static string Require(string? value, int minimum, int maximum, string field)
    {
        var trimmed = (value ?? string.Empty).Trim();

        if (trimmed.Length < minimum || trimmed.Length > maximum)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The contract template {field} is {minimum} to {maximum} characters.",
                field);
        }

        return trimmed;
    }
}
