using Cantera.Domain.Common;

namespace Cantera.Application.Clients;

/// <summary>V2-121. The account created for a client organization.</summary>
public sealed record ClientUserView(
    Guid Id, Guid OrganizationId, string Email, string FullName);

public interface IClientUserDirectory
{
    Task<ClientUserView> CreateAsync(
        Guid organizationId, string? email, string? fullName, string? password, CancellationToken cancellationToken);
}

public sealed class ClientUserHandlers(IClientUserDirectory users)
{
    public Task<ClientUserView> CreateAsync(
        Guid organizationId, string? email, string? fullName, string? password, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@', StringComparison.Ordinal))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The account needs a valid email.", "email");
        }

        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The account needs its name.", "fullName");
        }

        if ((password ?? string.Empty).Length < 8)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The password is at least 8 characters.", "password");
        }

        return users.CreateAsync(organizationId, email, fullName, password, cancellationToken);
    }
}
