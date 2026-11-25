namespace Cantera.Application.Iam.Login;

/// <summary>Credentials as they arrive. Both fields are nullable so a malformed body is a refusal, not a crash.</summary>
public sealed record LoginCommand(string? Email, string? Password);
