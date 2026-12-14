namespace Cantera.Application.Iam.Profile;

/// <summary>
/// GET /auth/me: the account and the roles it holds right now. The client needs this
/// after sign-in to know what to draw, and a user with no role needs it to understand
/// why every other operation answers FORBIDDEN (RN-04).
/// </summary>
public sealed record MeResult(
    Guid Id,
    string Email,
    string FullName,
    bool MfaEnabled,
    bool MustChangePassword,
    IReadOnlyList<string> Roles);
