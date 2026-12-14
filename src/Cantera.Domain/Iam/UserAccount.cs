namespace Cantera.Domain.Iam;

/// <summary>
/// An operator of the system. Candidates never have an account (CAN-09), so every
/// row here is staff: requester, approver, recruiter, interviewer or administrator.
/// </summary>
public sealed partial class UserAccount
{
    /// <summary>Five failures lock the account; the sixth attempt is refused whatever it carries.</summary>
    public const int MaxFailedAttempts = 5;

    public static readonly TimeSpan LockoutWindow = TimeSpan.FromMinutes(15);

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Email { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string? PasswordHash { get; set; }

    public string? ExternalSubject { get; set; }

    public byte[]? MfaSecretEncrypted { get; set; }

    /// <summary>S-07. Last accepted TOTP step; a matching code from that step or earlier is a replay.</summary>
    public long? LastMfaStep { get; set; }

    /// <summary>S-07. The one challenge ticket that may become a session for this account.</summary>
    public Guid? MfaChallengeId { get; set; }

    public short FailedAttempts { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    public bool MustChangePassword { get; set; }

    public bool Active { get; set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// True while the account is inside its lock window. The window is time-based, not
    /// count-based: once it expires the account is usable again even if nobody resets it.
    /// </summary>
    public bool IsLocked(DateTimeOffset now) => LockedUntil is { } until && until > now;

    /// <summary>How long the lock has left, or null when there is no active lock.</summary>
    public TimeSpan? LockRemaining(DateTimeOffset now) =>
        LockedUntil is { } until && until > now ? until - now : null;

    /// <summary>
    /// Counts a rejected sign-in. The fifth one locks the account; the counter restarts
    /// because after the lock the budget is a fresh fifteen minutes, not a leftover count.
    /// </summary>
    public void RegisterFailedAttempt(DateTimeOffset now)
    {
        if (LockedUntil is { } until && until <= now)
        {
            LockedUntil = null;
            FailedAttempts = 0;
        }

        FailedAttempts++;

        if (FailedAttempts >= MaxFailedAttempts)
        {
            LockedUntil = now + LockoutWindow;
            FailedAttempts = 0;
        }
    }

    /// <summary>A valid credential clears both the counter and a lapsed lock.</summary>
    public void RegisterSuccessfulSignIn()
    {
        FailedAttempts = 0;
        LockedUntil = null;
    }

    /// <summary>S-07. Issues the single challenge ticket this account may exchange for a session.</summary>
    public void BeginMfaChallenge(Guid challengeId)
    {
        if (challengeId == Guid.Empty)
        {
            throw new InvalidOperationException("An MFA challenge needs its identifier.");
        }

        MfaChallengeId = challengeId;
    }

    /// <summary>
    /// S-07. Accepts a TOTP step only when it moves past the last accepted one and consumes the
    /// pending challenge, so neither a code nor a challenge can be replayed within its window.
    /// </summary>
    public bool TryAcceptMfaStep(long step)
    {
        if (LastMfaStep is { } last && step <= last)
        {
            return false;
        }

        LastMfaStep = step;
        MfaChallengeId = null;
        return true;
    }
}

