using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// V2-011. One row per candidate. The raw CURP and NSS arrive once, leave as a hash and a
/// ciphertext, and the audit entry names the fields without copying them. A candidate erased by
/// CAN-05 cannot receive a profile again.
/// </summary>
public sealed class EfCandidateProfileDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    ISensitiveData sensitive,
    IAuditWriter audit,
    IClock clock,
    ISecretProtector protector) : ICandidateProfileDirectory
{
    public async Task<CandidateProfileView?> GetAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var profile = await db.CandidateProfiles
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.CandidateId == candidateId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return profile is null ? null : ToView(profile);
    }

    public async Task<CandidateProfileView> SaveAsync(
        Guid candidateId, CandidateProfileData data, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var candidate = await db.Candidates
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == candidateId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.", field: "candidateId");

        if (candidate.AnonymizedAt is not null)
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "The candidate was erased; a new profile is not created for an erased person.",
                field: "candidateId");
        }

        var curp = (data.Curp ?? string.Empty).Trim().ToUpperInvariant();
        var nss = (data.Nss ?? string.Empty).Trim();
        var curpHash = sensitive.Hash(curp);
        var curpCiphertext = sensitive.Protect(curp);
        var nssCiphertext = sensitive.Protect(nss);

        var profile = await db.CandidateProfiles
            .SingleOrDefaultAsync(row => row.CandidateId == candidateId, cancellationToken);

        var created = profile is null;
        DateOnly? previousBirthDate = null;
        string? previousCurpHash = null;

        if (profile is null)
        {
            profile = CandidateProfile.Create(
                TenantId(),
                candidateId,
                data,
                curpHash,
                curpCiphertext,
                nssCiphertext,
                now);

            db.CandidateProfiles.Add(profile);
        }
        else
        {
            previousBirthDate = profile.BirthDate;
            previousCurpHash = profile.CurpHash;
            profile.Update(data, curpHash, curpCiphertext, nssCiphertext, now);
        }

        ProtectProfile(profile);

        // V2-012. The portal compares the same hash the profile just wrote. If the candidate was
        // created before this release, the identity is born here instead of being left behind.
        var identity = await db.CandidatePortalIdentities
            .SingleOrDefaultAsync(row => row.CandidateId == candidateId, cancellationToken);

        if (identity is null)
        {
            db.CandidatePortalIdentities.Add(
                CandidatePortalIdentity.Create(TenantId(), candidateId, curpHash, now));
        }
        else
        {
            identity.SetCurpHash(curpHash, now);
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            entity: "candidate_profile",
            entityId: profile.Id,
            action: created ? "create" : "update",
            before: created
                ? null
                : new { birthDate = previousBirthDate, curpHash = previousCurpHash },
            after: new
            {
                birthDate = profile.BirthDate,
                curpHash = profile.CurpHash,
                curpMasked = sensitive.Mask(curp),
                addressProtected = true,
            },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return ToView(profile);
    }

    private CandidateProfileView ToView(CandidateProfile profile)
    {
        var curp = sensitive.Reveal(profile.CurpCiphertext);
        var nss = sensitive.Reveal(profile.NssCiphertext);

        return new CandidateProfileView(
            profile.CandidateId,
            curp,
            sensitive.Mask(curp),
            nss,
            profile.BirthDate,
            ProtectedText.Reveal(protector, profile.Street),
            ProtectedText.Reveal(protector, profile.ExteriorNumber),
            ProtectedText.RevealNullable(protector, profile.InteriorNumber),
            ProtectedText.Reveal(protector, profile.Neighborhood),
            ProtectedText.Reveal(protector, profile.City),
            ProtectedText.Reveal(protector, profile.State),
            ProtectedText.Reveal(protector, profile.PostalCode),
            ProtectedText.Reveal(protector, profile.EmergencyName),
            ProtectedText.Reveal(protector, profile.EmergencyRelationship),
            ProtectedText.Reveal(protector, profile.EmergencyPhone),
            profile.UpdatedAt);
    }

    private void ProtectProfile(CandidateProfile profile)
    {
        profile.Street = ProtectedText.Protect(protector, profile.Street);
        profile.ExteriorNumber = ProtectedText.Protect(protector, profile.ExteriorNumber);
        profile.InteriorNumber = ProtectedText.ProtectNullable(protector, profile.InteriorNumber);
        profile.Neighborhood = ProtectedText.Protect(protector, profile.Neighborhood);
        profile.City = ProtectedText.Protect(protector, profile.City);
        profile.State = ProtectedText.Protect(protector, profile.State);
        profile.PostalCode = ProtectedText.Protect(protector, profile.PostalCode);
        profile.EmergencyName = ProtectedText.Protect(protector, profile.EmergencyName);
        profile.EmergencyRelationship = ProtectedText.Protect(protector, profile.EmergencyRelationship);
        profile.EmergencyPhone = ProtectedText.Protect(protector, profile.EmergencyPhone);
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A candidate profile is written inside a tenant; none is bound.");
}
