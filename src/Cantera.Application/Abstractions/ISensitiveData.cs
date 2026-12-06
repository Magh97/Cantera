namespace Cantera.Application.Abstractions;

/// <summary>
/// V2-011. The one place that turns a sensitive identifier into what the database keeps: a
/// deterministic hash for verification, a ciphertext for the authorized reader and a mask for the
/// screens that only need to confirm the value exists. The clear value crosses this boundary once.
/// </summary>
public interface ISensitiveData
{
    string Protect(string value);

    string Reveal(string value);

    string Hash(string value);

    string Mask(string value);
}
