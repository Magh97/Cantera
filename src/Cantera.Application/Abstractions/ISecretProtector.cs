namespace Cantera.Application.Abstractions;

/// <summary>
/// NOT-03 and TEN-03. A tenant secret is written encrypted and read only by the adapter that needs
/// it. The interface keeps the plaintext out of the settings view: a secret that comes back is a
/// secret that leaked through a read somebody did not need to make.
/// </summary>
public interface ISecretProtector
{
    byte[] Protect(string secret);

    string Unprotect(byte[] payload);
}
