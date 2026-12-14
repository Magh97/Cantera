using Cantera.Application.Abstractions;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using System.Security.Cryptography;

namespace Cantera.Application.Iam.Users;

public sealed record UserView(
    Guid Id,
    string Email,
    string FullName,
    bool Active,
    bool MustChangePassword,
    IReadOnlyList<string> Roles);

public sealed record UserWithRoles(UserAccount Account, IReadOnlyList<string> Roles);

public sealed record CreatedUserResult(UserView User, string? TemporaryPassword);

public sealed record PagedUsers(IReadOnlyList<UserView> Items, int Total, int Page, int Size);

/// <summary>
/// The account store. Role sets are replaced whole, never edited field by field: IAM-04 asks
/// for a replaceable set, and a set that can be edited in place has states that are nobody's
/// intention.
/// </summary>
public interface IUserDirectory
{
    Task<(IReadOnlyList<UserWithRoles> Items, int Total)> ListAsync(int page, int size, CancellationToken cancellationToken);

    Task<UserWithRoles?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Role>> RolesAsync(CancellationToken cancellationToken);

    Task<int> CountActiveAdministratorsAsync(CancellationToken cancellationToken);

    /// <summary>The addresses holding a role: a message for "dirección" is not one person.</summary>
    Task<IReadOnlyList<string>> EmailsInRoleAsync(string roleKey, CancellationToken cancellationToken);

    Task<UserAccount> AddAsync(UserAccount user, CancellationToken cancellationToken);

    Task UpdateAsync(UserAccount user, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ReplaceRolesAsync(
        Guid userId, IReadOnlyCollection<string> roleKeys, CancellationToken cancellationToken);
}

/// <summary>
/// IAM-03, IAM-04 and IAM-06 in one place. Two rules protect the installation from its own
/// administrator: nobody deactivates themselves, and nobody removes their own administrator
/// role while they are the last one. Both are the same class of accident — an admin locking
/// everyone out of the product on a Friday.
/// </summary>
public sealed class UserAdministrationHandlers(
    IUserDirectory users,
    IPasswordHasher passwords,
    ISessionStore sessions,
    IClock clock,
    ICurrentTenant currentTenant)
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    public async Task<PagedUsers> ListAsync(int page, int size, CancellationToken cancellationToken)
    {
        var wantedPage = page < 1 ? 1 : page;
        var wantedSize = size is < 1 or > 200 ? 50 : size;

        var (items, total) = await users.ListAsync(wantedPage, wantedSize, cancellationToken);

        return new PagedUsers(items.Select(View).ToList(), total, wantedPage, wantedSize);
    }

    public async Task<UserView> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await users.FindAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The user does not exist.");

        return View(user);
    }

    public async Task<CreatedUserResult> CreateAsync(
        string? email, string? fullName, IReadOnlyCollection<string>? roleKeys, string? password, CancellationToken cancellationToken)
    {
        var account = new UserAccount
        {
            TenantId = currentTenant.TenantId
                ?? throw new InvalidOperationException("A user is created inside a tenant; none is bound."),
        };
        account.Register(email ?? string.Empty, fullName ?? string.Empty);

        var temporaryPassword = string.IsNullOrWhiteSpace(password) ? GenerateTemporaryPassword() : null;
        var chosen = password ?? temporaryPassword!;

        if (chosen.Length < UserAccount.MinimumPasswordLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The password needs at least {UserAccount.MinimumPasswordLength} characters.",
                field: "password");
        }

        if (chosen.Length > UserAccount.MaximumPasswordLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The password cannot exceed {UserAccount.MaximumPasswordLength} characters.",
                field: "password");
        }

        account.SetPassword(await passwords.HashAsync(chosen, cancellationToken), mustChange: temporaryPassword is not null);

        var saved = await users.AddAsync(account, cancellationToken);
        var roles = await users.ReplaceRolesAsync(saved.Id, roleKeys ?? [], cancellationToken);

        return new CreatedUserResult(View(new UserWithRoles(saved, roles)), temporaryPassword);
    }

    public async Task<UserView> UpdateAsync(
        Guid id, Guid actorId, Primitives.Patch<string> fullName, Primitives.Patch<string> email, Primitives.Patch<bool> active,
        CancellationToken cancellationToken)
    {
        var user = await users.FindAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The user does not exist.");

        if (fullName.IsSet || email.IsSet)
        {
            user.Account.UpdateProfile(
                fullName.IsSet ? fullName.Value : user.Account.FullName,
                email.IsSet ? email.Value : user.Account.Email);
        }

        if (active.IsSet)
        {
            if (!active.Value && id == actorId)
            {
                throw new DomainException(ErrorCodes.Conflict, "An account cannot deactivate itself.");
            }

            if (active.Value)
            {
                user.Account.Activate();
            }
            else
            {
                user.Account.Deactivate();
            }
        }

        await users.UpdateAsync(user.Account, cancellationToken);

        return View(user);
    }

    /// <summary>
    /// Issues a temporary credential and revokes every session the account had open: a reset
    /// that leaves the old token alive is a reset that did not reset anything.
    /// </summary>
    public async Task<string> ResetPasswordAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await users.FindAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The user does not exist.");

        var temporary = GenerateTemporaryPassword();
        user.Account.SetPassword(await passwords.HashAsync(temporary, cancellationToken), mustChange: true);
        await users.UpdateAsync(user.Account, cancellationToken);
        await sessions.RevokeAllForUserAsync(user.Account.Id, clock.UtcNow, cancellationToken);

        return temporary;
    }

    public async Task<IReadOnlyList<string>> SetRolesAsync(
        Guid id, Guid actorId, IReadOnlyCollection<string>? roleKeys, CancellationToken cancellationToken)
    {
        var wanted = roleKeys ?? [];

        if (id == actorId && !wanted.Contains(RoleKeys.Administrator, StringComparer.Ordinal))
        {
            var administrators = await users.CountActiveAdministratorsAsync(cancellationToken);

            if (administrators <= 1)
            {
                throw new DomainException(
                    ErrorCodes.Conflict,
                    "Removing your own administrator role would leave the installation without one.");
            }
        }

        _ = await users.FindAsync(id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The user does not exist.");

        return await users.ReplaceRolesAsync(id, wanted, cancellationToken);
    }

    private static UserView View(UserWithRoles user) => new(
        user.Account.Id,
        user.Account.Email,
        user.Account.FullName,
        user.Account.Active,
        user.Account.MustChangePassword,
        user.Roles.Order(StringComparer.Ordinal).ToList());

    private static string GenerateTemporaryPassword() =>
        RandomNumberGenerator.GetString(Alphabet, 20);
}

