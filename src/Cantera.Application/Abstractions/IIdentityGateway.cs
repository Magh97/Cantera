using Cantera.Domain.Iam;

namespace Cantera.Application.Abstractions;

/// <summary>
/// The two persistence operations the sign-in use case needs, and no more. It is not a
/// generic repository: a table or a query that sign-in does not need has no door here,
/// which is the point of a typed port instead of <c>IRepository&lt;T&gt;</c>.
///
/// Each method binds the installation tenant before touching a row, because sign-in is
/// the one operation that runs before a session exists and row-level security answers
/// with zero rows until a tenant is bound.
/// </summary>
public interface IIdentityGateway
{
    Task<UserAccount?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);

    /// <summary>IAM-09. The second step of sign-in and enrollment name the account by id.</summary>
    Task<UserAccount?> FindByIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>IAM-08. The directory subject is the account's durable link to the provider.</summary>
    Task<UserAccount?> FindByExternalSubjectAsync(string subject, CancellationToken cancellationToken);

    /// <summary>The role keys the account holds, read now instead of at issue time.</summary>
    Task<IReadOnlySet<string>> RolesAsync(Guid userId, CancellationToken cancellationToken);

    Task SaveAsync(UserAccount user, RefreshToken? refreshToken, CancellationToken cancellationToken);
}
