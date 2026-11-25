namespace Cantera.Application.Iam;

/// <summary>
/// The pair a session operation returns. Sign-in and rotation answer with the same shape,
/// because a client that refreshes should not have to learn a second contract mid-session.
/// </summary>
public sealed record SessionPair(string AccessToken, string RefreshToken, int ExpiresIn);
