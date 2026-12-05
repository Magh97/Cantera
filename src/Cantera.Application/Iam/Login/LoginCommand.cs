namespace Cantera.Application.Iam.Login;

/// <summary>Credentials as they arrive, plus the code when the account has a second factor. Every field is nullable so a malformed body is a refusal, not a crash.</summary>
public sealed record LoginCommand(string? Email, string? Password, string? Code = null);
