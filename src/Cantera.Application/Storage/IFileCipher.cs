namespace Cantera.Application.Storage;

/// <summary>
/// S-01. Encrypts the bytes of a stored file with a key derived for the bound tenant. The storage
/// key and tenant are authenticated as associated data, so a file moved to another key or tenant
/// fails to open instead of decrypting into something else.
/// </summary>
public interface IFileCipher
{
    byte[] Protect(byte[] plaintext, string storageKey, Guid? tenantId);

    byte[] Reveal(byte[] stored, string storageKey, Guid? tenantId);
}
