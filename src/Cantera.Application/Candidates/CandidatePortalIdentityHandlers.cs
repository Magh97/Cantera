namespace Cantera.Application.Candidates;

/// <summary>V2-012. The portal access as RH sees it: the link id, its window and its state.</summary>
public sealed record CandidatePortalIdentityView(
    Guid CandidateId,
    Guid AccessId,
    DateTimeOffset ExpiresAt,
    short Attempts,
    DateTimeOffset? LockedUntil,
    DateTimeOffset? LastAccessAt,
    bool HasCurp);

/// <summary>
/// V2-012. The portal identity is generated when the candidate is created or on demand. It stores
/// the access id and the CURP hash; the clear value stays in the profile ciphertext. Verification
/// counts failures, locks after five and answers with the candidate only when every check passes.
/// </summary>
public interface ICandidatePortalIdentityDirectory
{
    Task<CandidatePortalIdentityView> EnsureAsync(Guid candidateId, CancellationToken cancellationToken);

    Task<CandidatePortalIdentityView?> GetAsync(Guid candidateId, CancellationToken cancellationToken);

    Task<CandidatePortalIdentityView> ReissueAsync(Guid candidateId, CancellationToken cancellationToken);

    /// <summary>V2-021. The audit entry of one send, inside its own tenant transaction.</summary>
    Task RecordSendAsync(
        Guid candidateId,
        bool emailSent,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken);

    Task<Guid> VerifyAsync(Guid accessId, string curp, CancellationToken cancellationToken);
}
