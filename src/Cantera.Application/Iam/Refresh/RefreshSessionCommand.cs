namespace Cantera.Application.Iam.Refresh;

/// <summary>The opaque token the client received at sign-in or at the last rotation.</summary>
public sealed record RefreshSessionCommand(string? RefreshToken);
