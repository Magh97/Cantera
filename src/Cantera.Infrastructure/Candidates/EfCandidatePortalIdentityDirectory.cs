using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// V2-012. One portal identity per candidate. The access id is a v4 GUID; the CURP is compared
/// against the stored hash with a fixed-time comparison, five failures lock the link for fifteen
/// minutes, and a reissue replaces the access id and its window.
/// </summary>
public sealed class EfCandidatePortalIdentityDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    ISensitiveData sensitive,
    IAuditWriter audit,
    IClock clock) : ICandidatePortalIdentityDirectory
{
    public async Task<CandidatePortalIdentityView> EnsureAsync(
        Guid candidateId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        await RequireCandidateAsync(candidateId, cancellationToken);
        var curpHash = await CurrentHashAsync(candidateId, cancellationToken);

        var identity = await db.CandidatePortalIdentities
            .SingleOrDefaultAsync(row => row.CandidateId == candidateId, cancellationToken);

        if (identity is null)
        {
            identity = CandidatePortalIdentity.Create(TenantId(), candidateId, curpHash, now);
            db.CandidatePortalIdentities.Add(identity);
        }
        else if (curpHash is not null && identity.CurpHash != curpHash)
        {
            identity.SetCurpHash(curpHash, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return ToView(identity);
    }

    public async Task<CandidatePortalIdentityView?> GetAsync(
        Guid candidateId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var identity = await db.CandidatePortalIdentities
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.CandidateId == candidateId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return identity is null ? null : ToView(identity);
    }

    public async Task<CandidatePortalIdentityView> ReissueAsync(
        Guid candidateId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        await RequireCandidateAsync(candidateId, cancellationToken);
        var curpHash = await CurrentHashAsync(candidateId, cancellationToken);

        var identity = await db.CandidatePortalIdentities
            .SingleOrDefaultAsync(row => row.CandidateId == candidateId, cancellationToken);

        if (identity is null)
        {
            identity = CandidatePortalIdentity.Create(TenantId(), candidateId, curpHash, now);
            db.CandidatePortalIdentities.Add(identity);
        }
        else
        {
            identity.Reissue(curpHash, now);
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "candidate_portal_identity",
            entityId: identity.Id,
            action: "reissue",
            before: null,
            after: new { candidateId, expiresAt = identity.ExpiresAt, hasCurp = identity.CurpHash is not null },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(identity);
    }

    public async Task RecordSendAsync(
        Guid candidateId,
        bool emailSent,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        await audit.WriteAsync(
            entity: "candidate_portal_identity",
            entityId: candidateId,
            action: "send",
            before: null,
            after: new { emailSent, expiresAt },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<Guid> VerifyAsync(
        Guid accessId, string curp, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var identity = await db.CandidatePortalIdentities
            .SingleOrDefaultAsync(row => row.AccessId == accessId, cancellationToken);

        if (identity is null)
        {
            await transaction.CommitAsync(cancellationToken);
            throw new DomainException(ErrorCodes.Unauthorized, "The portal access is not valid.");
        }

        identity.RevealCandidate(now);

        // V2-023. The first access enrolls the CURP: the candidate has no profile yet, so there is
        // no hash to compare. The link plus a well-formed CURP becomes the credential once; the
        // profile save then validates the date and the rest of the record.
        if (identity.CurpHash is null)
        {
            var enrolled = (curp ?? string.Empty).Trim().ToUpperInvariant();

            if (!CandidateProfile.IsCurpFormat(enrolled))
            {
                identity.RegisterFailure(now);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                throw new DomainException(ErrorCodes.Unauthorized, "The portal access is not valid.");
            }

            identity.SetCurpHash(sensitive.Hash(enrolled), now);
            identity.RegisterSuccess(now);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return identity.CandidateId;
        }

        var normalized = (curp ?? string.Empty).Trim().ToUpperInvariant();
        var matches = identity.CurpHash is not null
            && sensitive.VerifyHash(normalized, identity.CurpHash);

        if (!matches)
        {
            identity.RegisterFailure(now);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw new DomainException(ErrorCodes.Unauthorized, "The portal access is not valid.");
        }

        // S-05. A legacy SHA-256 hash or one written with a previous key is rewritten with the
        // current key in the same transaction that accepted the CURP, so the next dump is not
        // brute-forceable without the key ring.
        if (sensitive.NeedsHashUpgrade(normalized, identity.CurpHash!))
        {
            var upgraded = sensitive.Hash(normalized);
            identity.SetCurpHash(upgraded, now);
            var profile = await db.CandidateProfiles
                .SingleOrDefaultAsync(row => row.CandidateId == identity.CandidateId, cancellationToken);

            profile?.SetCurpHash(upgraded, now);
        }

        identity.RegisterSuccess(now);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return identity.CandidateId;
    }

    private async Task RequireCandidateAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        var candidate = await db.Candidates
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == candidateId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.", field: "candidateId");

        if (candidate.AnonymizedAt is not null)
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "The candidate was erased; a portal access is not issued for an erased person.",
                field: "candidateId");
        }
    }

    private async Task<string?> CurrentHashAsync(Guid candidateId, CancellationToken cancellationToken) =>
        await db.CandidateProfiles.AsNoTracking()
            .Where(profile => profile.CandidateId == candidateId)
            .Select(profile => profile.CurpHash)
            .SingleOrDefaultAsync(cancellationToken);

    private static CandidatePortalIdentityView ToView(CandidatePortalIdentity identity) => new(
        identity.CandidateId,
        identity.AccessId,
        identity.ExpiresAt,
        identity.Attempts,
        identity.LockedUntil,
        identity.LastAccessAt,
        identity.CurpHash is not null);

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A portal identity is written inside a tenant; none is bound.");
}
