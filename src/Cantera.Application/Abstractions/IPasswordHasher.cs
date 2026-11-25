namespace Cantera.Application.Abstractions;

/// <summary>
/// Argon2id behind a port, so replacing the library or its parameters is one adapter
/// and not a search across the codebase.
/// </summary>
public interface IPasswordHasher
{
    Task<string> HashAsync(string password, CancellationToken cancellationToken = default);

    /// <summary>
    /// Verifies a password against a stored hash. A null or empty hash still spends the
    /// same work, so an unknown email and a wrong password take the same time: a fast
    /// answer for an unknown account is an account enumeration oracle.
    /// </summary>
    Task<bool> VerifyAsync(string? hash, string password, CancellationToken cancellationToken = default);
}
