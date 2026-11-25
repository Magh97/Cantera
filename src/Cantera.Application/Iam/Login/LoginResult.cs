namespace Cantera.Application.Iam.Login;

/// <summary>
/// What the endpoint returns. Tokens only: the profile has its own operation
/// (<c>GET /auth/me</c>), so the sign-in response does not quietly become a second
/// contract that has to be kept in sync.
/// </summary>
public sealed record LoginResult(string AccessToken, string RefreshToken, int ExpiresIn);
