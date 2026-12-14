namespace Cantera.Api.Security;

/// <summary>
/// S-04. Refuses to start outside Development with a signing key or database password that is
/// published in this repository. A known signing key lets anyone forge an administrator token;
/// a default database password is the first thing a scanner tries.
/// </summary>
public static class StartupGuards
{
    private static readonly string[] KnownSigningKeys =
    [
        "dev-only-signing-key-change-me-0123456789abcdef",
        "container-signing-key-change-me-0123456789abcdef",
    ];

    private static readonly string[] PlaceholderMarkers =
    [
        "change-me",
        "dev-only",
        "container-signing-key",
        "replace-with",
    ];

    public static void EnsureUsable(string? signingKey, string? connectionString, bool isDevelopment)
    {
        if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32)
        {
            throw new InvalidOperationException(
                "Auth:SigningKey is missing or shorter than 32 characters. Set Auth__SigningKey on the host.");
        }

        if (isDevelopment)
        {
            return;
        }

        if (KnownSigningKeys.Contains(signingKey, StringComparer.Ordinal)
            || PlaceholderMarkers.Any(marker => signingKey.Contains(marker, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                "Auth:SigningKey is a development or placeholder key. Generate a random secret for Production.");
        }

        if (UsesDefaultPassword(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:Default uses the development database password. " +
                "Set a unique password for Production.");
        }
    }

    private static bool UsesDefaultPassword(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        foreach (var pair in connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=', StringComparison.Ordinal);

            if (separator <= 0)
            {
                continue;
            }

            var name = pair[..separator].Trim();
            var value = pair[(separator + 1)..].Trim().Trim('"');

            if ((name.Equals("Password", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Pwd", StringComparison.OrdinalIgnoreCase))
                && (string.Equals(value, "cantera", StringComparison.Ordinal)
                    || value.Contains("replace-with", StringComparison.OrdinalIgnoreCase)
                    || value.Contains("change-me", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }
}
