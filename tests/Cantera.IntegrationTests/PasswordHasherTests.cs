using Cantera.Infrastructure.Identity;

namespace Cantera.IntegrationTests;

/// <summary>
/// NFR-4.2 and S-17. The hasher parameters are the ones the document states; the PHC string
/// carries them with every hash so an older row still verifies with its own values.
/// </summary>
public sealed class PasswordHasherTests
{
    [Fact]
    public async Task The_hasher_uses_argon2id_with_the_documented_parameters()
    {
        var hasher = new Argon2PasswordHasher();

        var hash = await hasher.HashAsync("Contraseña de prueba 2026!");

        Assert.StartsWith("$argon2id$v=19$m=65536,t=3,p=4$", hash, StringComparison.Ordinal);
        Assert.True(await hasher.VerifyAsync(hash, "Contraseña de prueba 2026!"));
        Assert.False(await hasher.VerifyAsync(hash, "Otra contraseña 2026!"));
    }
}
