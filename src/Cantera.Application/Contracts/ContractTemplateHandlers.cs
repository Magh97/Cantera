using Cantera.Application.Abstractions;
using Cantera.Domain.Common;
using Cantera.Domain.Contracts;
using Cantera.Domain.Offers;

namespace Cantera.Application.Contracts;

/// <summary>V2-069. A contract template as the catalogue shows it.</summary>
public sealed record ContractTemplateView(
    Guid Id,
    string Name,
    string ContractType,
    string Body,
    bool Active,
    DateTimeOffset UpdatedAt);

public interface IContractTemplateDirectory
{
    Task<IReadOnlyList<ContractTemplateView>> ListAsync(CancellationToken cancellationToken);

    Task<ContractTemplateView> CreateAsync(
        string? name, string? contractType, string? body, Guid actorId, CancellationToken cancellationToken);

    Task<ContractTemplateView> UpdateAsync(
        Guid id,
        string? name,
        string? contractType,
        string? body,
        bool active,
        Guid actorId,
        CancellationToken cancellationToken);
}

/// <summary>
/// V2-069. The catalogue of contract templates. One name per tenant, and the type is one of the four
/// the product knows, so the signed contract can always name a template of its own type.
/// </summary>
public sealed class ContractTemplateHandlers(IContractTemplateDirectory templates)
{
    public Task<IReadOnlyList<ContractTemplateView>> ListAsync(CancellationToken cancellationToken) =>
        templates.ListAsync(cancellationToken);

    public Task<ContractTemplateView> CreateAsync(
        string? name, string? contractType, string? body, Guid actorId, CancellationToken cancellationToken) =>
        templates.CreateAsync(name, contractType, body, actorId, cancellationToken);

    public Task<ContractTemplateView> UpdateAsync(
        Guid id,
        string? name,
        string? contractType,
        string? body,
        bool active,
        Guid actorId,
        CancellationToken cancellationToken) =>
        templates.UpdateAsync(id, name, contractType, body, active, actorId, cancellationToken);

    /// <summary>The schema's word for a contract type, or a validation failure.</summary>
    public static ContractType ParseType(string? value)
    {
        var word = (value ?? string.Empty).Trim().ToLowerInvariant();

        return word switch
        {
            "permanent" => ContractType.Permanent,
            "temporary" => ContractType.Temporary,
            "internship" => ContractType.Internship,
            "other" => ContractType.Other,
            _ => throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The contract type is permanent, temporary, internship or other.",
                "contractType"),
        };
    }

    public static string WordOf(ContractType type) => type switch
    {
        ContractType.Permanent => "permanent",
        ContractType.Temporary => "temporary",
        ContractType.Internship => "internship",
        _ => "other",
    };
}
