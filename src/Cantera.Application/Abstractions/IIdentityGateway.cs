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

    Task SaveAsync(UserAccount user, RefreshToken? refreshToken, CancellationToken cancellationToken);
}
