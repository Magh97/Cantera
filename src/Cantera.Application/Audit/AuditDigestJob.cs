namespace Cantera.Application.Audit;

/// <summary>
/// G4. The daily external audit digest: one signed file per tenant and closed UTC day, chained to
/// the most recent earlier digest. It lives outside the database so deleting or editing audit rows
/// cannot rewrite the evidence the chain already committed to.
/// </summary>
public interface IAuditDigestJob
{
    /// <summary>
    /// Writes the digest for every closed day still missing, ending with the day before the
    /// current UTC day. Days that already have a digest are left untouched.
    /// </summary>
    Task<AuditDigestResult> RunAsync(CancellationToken cancellationToken);
}

public sealed record AuditDigestResult(DateOnly Date, string FilePath, int EntryCount, bool Created);

/// <summary>
/// G4. Keyed signature for the audit digest, separated from the identifier hash so the two never
/// share a domain. Verification tries the current key and the previous ones from the key ring.
/// </summary>
public interface IAuditDigestSigner
{
    string Sign(string payload);

    bool Verify(string payload, string signature);
}
