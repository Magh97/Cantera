using Cantera.Domain.Common;

namespace Cantera.Domain.Candidates;

/// <summary>
/// V2-012. The portal access of one candidate. The row carries the public access id, the CURP hash
/// that verifies the second factor, the expiry, the failed attempts and the lock. The clear CURP is
/// not here: the profile keeps the ciphertext and this row only compares the hash.
/// </summary>
public sealed class CandidatePortalIdentity
{
    public const int AccessDays = 30;
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutWindow = TimeSpan.FromMinutes(15);

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid CandidateId { get; set; }

    /// <summary>A v4 GUID, not the ordered v7 used for rows: a guessable link is not an access.</summary>
    public Guid AccessId { get; set; }

    /// <summary>Null until the candidate has a profile with a CURP.</summary>
    public string? CurpHash { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public short Attempts { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    public DateTimeOffset? LastAccessAt { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static CandidatePortalIdentity Create(
        Guid tenantId,
        Guid candidateId,
        string? curpHash,
        DateTimeOffset now) =>
        new()
        {
            TenantId = tenantId,
            CandidateId = candidateId,
            AccessId = Guid.NewGuid(),
            CurpHash = curpHash,
            ExpiresAt = now.AddDays(AccessDays),
            CreatedAt = now,
            UpdatedAt = now,
        };

    public bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;

    public bool IsLocked(DateTimeOffset now) => LockedUntil is { } until && until > now;

    public TimeSpan? LockRemaining(DateTimeOffset now) =>
        LockedUntil is { } until && until > now ? until - now : null;

    /// <summary>V2-012. The profile save refreshes the hash the portal compares.</summary>
    public void SetCurpHash(string curpHash, DateTimeOffset now)
    {
        CurpHash = string.IsNullOrWhiteSpace(curpHash)
            ? throw new InvalidOperationException("A portal identity is refreshed with a CURP hash.")
            : curpHash;
        UpdatedAt = now;
    }

    /// <summary>V2-021. A new link invalidates the previous one and starts a new window.</summary>
    public void Reissue(string? curpHash, DateTimeOffset now)
    {
        AccessId = Guid.NewGuid();
        ExpiresAt = now.AddDays(AccessDays);
        Attempts = 0;
        LockedUntil = null;
        UpdatedAt = now;

        if (!string.IsNullOrWhiteSpace(curpHash))
        {
            CurpHash = curpHash;
        }
    }

    /// <summary>V2-012. Five failures lock the access for fifteen minutes, like a user account.</summary>
    public void RegisterFailure(DateTimeOffset now)
    {
        Attempts++;

        if (Attempts >= MaxFailedAttempts)
        {
            Attempts = 0;
            LockedUntil = now.Add(LockoutWindow);
        }

        UpdatedAt = now;
    }

    public void RegisterSuccess(DateTimeOffset now)
    {
        Attempts = 0;
        LockedUntil = null;
        LastAccessAt = now;
        UpdatedAt = now;
    }

    /// <summary>V2-014. The identity answers with the candidate only when every check passes.</summary>
    public Guid RevealCandidate(DateTimeOffset now)
    {
        if (CurpHash is null)
        {
            throw new DomainException(
                ErrorCodes.Unauthorized,
                "The portal access is not active yet.");
        }

        if (IsExpired(now))
        {
            throw new DomainException(
                ErrorCodes.Unauthorized,
                "The portal access expired.");
        }

        if (IsLocked(now))
        {
            throw new DomainException(
                ErrorCodes.AccountLocked,
                "The portal access is locked after too many attempts.",
                retryAfterSeconds: (int)Math.Ceiling(LockRemaining(now)!.Value.TotalSeconds));
        }

        return CandidateId;
    }
}
