using Cantera.Application.Abstractions;
using Konscious.Security.Cryptography;
using System.Security.Cryptography;
using System.Text;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// Argon2id with fixed parameters, stored in the PHC string format so the parameters
/// travel with the hash. A hash written with weaker settings still verifies with its own
/// numbers, which is what makes an upgrade possible without forcing every user to reset.
/// </summary>
public sealed class Argon2PasswordHasher : IPasswordHasher
{
    private const int MemoryKilobytes = 65536;
    private const int Iterations = 3;
    private const int Parallelism = 4;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private const string Prefix = "$argon2id$v=19$";

    private readonly Lazy<Task<string>> _timingEqualiser;

    public Argon2PasswordHasher()
    {
        _timingEqualiser = new Lazy<Task<string>>(
            () => HashAsync("timing-equaliser-not-a-credential"),
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public async Task<string> HashAsync(string password, CancellationToken cancellationToken = default)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = await DeriveAsync(password, salt, MemoryKilobytes, Iterations, Parallelism, cancellationToken);

        return $"{Prefix}m={MemoryKilobytes},t={Iterations},p={Parallelism}"
             + $"${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public async Task<bool> VerifyAsync(string? hash, string password, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(hash))
        {
            // An unknown account still pays for a derivation, so the answer arrives in
            // the same time as a wrong password and cannot be used to enumerate emails.
            await VerifyCoreAsync(await _timingEqualiser.Value, password, cancellationToken);
            return false;
        }

        return await VerifyCoreAsync(hash, password, cancellationToken);
    }

    private static async Task<bool> VerifyCoreAsync(string stored, string password, CancellationToken cancellationToken)
    {
        if (!TryParse(stored, out var salt, out var expected, out var memory, out var iterations, out var parallelism))
        {
            return false;
        }

        var actual = await DeriveAsync(password, salt, memory, iterations, parallelism, cancellationToken);

        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    private static async Task<byte[]> DeriveAsync(
        string password, byte[] salt, int memory, int iterations, int parallelism, CancellationToken cancellationToken)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            MemorySize = memory,
            Iterations = iterations,
            DegreeOfParallelism = parallelism,
        };

        return await argon2.GetBytesAsync(HashBytes);
    }

    private static bool TryParse(
        string stored, out byte[] salt, out byte[] hash, out int memory, out int iterations, out int parallelism)
    {
        salt = [];
        hash = [];
        memory = 0;
        iterations = 0;
        parallelism = 0;

        if (!stored.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = stored[Prefix.Length..].Split('$');
        if (parts.Length != 3)
        {
            return false;
        }

        foreach (var parameter in parts[0].Split(','))
        {
            var pair = parameter.Split('=');
            if (pair.Length != 2 || !int.TryParse(pair[1], out var value))
            {
                return false;
            }

            switch (pair[0])
            {
                case "m": memory = value; break;
                case "t": iterations = value; break;
                case "p": parallelism = value; break;
                default: return false;
            }
        }

        if (memory <= 0 || iterations <= 0 || parallelism <= 0)
        {
            return false;
        }

        try
        {
            salt = Convert.FromBase64String(parts[1]);
            hash = Convert.FromBase64String(parts[2]);
        }
        catch (FormatException)
        {
            return false;
        }

        return salt.Length > 0 && hash.Length > 0;
    }
}
