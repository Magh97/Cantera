using Cantera.Api.Security;

namespace Cantera.IntegrationTests;

/// <summary>
/// S-04. The keys and passwords that live in the repository cannot start a Production service:
/// a known signing key is a forged-administrator token waiting to happen.
/// </summary>
public sealed class StartupGuardsTests
{
    private const string Strong = "random-production-signing-key-0123456789abcdef";

    [Theory]
    [InlineData("dev-only-signing-key-change-me-0123456789abcdef")]
    [InlineData("container-signing-key-change-me-0123456789abcdef")]
    [InlineData("my-change-me-key-that-is-long-enough-0123456789")]
    [InlineData("replace-with-a-random-signing-key-of-at-least-32-characters")]
    public void A_development_or_placeholder_signing_key_is_refused_outside_development(string key)
    {
        var failure = Assert.Throws<InvalidOperationException>(() =>
            StartupGuards.EnsureUsable(key, "Host=db;Password=strong-password", isDevelopment: false));

        Assert.Contains("SigningKey", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_short_signing_key_is_refused_even_in_development()
    {
        Assert.Throws<InvalidOperationException>(() =>
            StartupGuards.EnsureUsable("short", "Host=db;Password=strong-password", isDevelopment: true));
    }

    [Fact]
    public void The_default_database_password_is_refused_outside_development()
    {
        var failure = Assert.Throws<InvalidOperationException>(() =>
            StartupGuards.EnsureUsable(Strong, "Host=db;Username=cantera_app;Password=cantera", isDevelopment: false));

        Assert.Contains("database password", failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Host=db;Username=cantera;Password=replace-with-a-random-owner-password")]
    [InlineData("Host=db;Username=cantera;Password=change-me")]
    public void The_example_environment_passwords_are_refused_outside_development(string connection)
    {
        Assert.Throws<InvalidOperationException>(() =>
            StartupGuards.EnsureUsable(Strong, connection, isDevelopment: false));
    }

    [Fact]
    public void Development_accepts_the_development_key_and_password()
    {
        StartupGuards.EnsureUsable(
            "dev-only-signing-key-change-me-0123456789abcdef",
            "Host=localhost;Username=cantera_app;Password=cantera",
            isDevelopment: true);
    }

    [Fact]
    public void Production_accepts_a_random_key_and_a_unique_password()
    {
        StartupGuards.EnsureUsable(
            Strong,
            "Host=db;Username=cantera_app;Password=a-unique-secret",
            isDevelopment: false);
    }
}
