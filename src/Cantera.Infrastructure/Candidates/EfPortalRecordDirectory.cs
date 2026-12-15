using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Application.Health;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// V2-015. The candidate's own record. The read masks the CURP and the NSS; the write accepts the
/// identifiers only when the profile is being created (or corrected) and keeps the stored ones
/// otherwise. The profile, the identity hash, the audit entry, the candidate event and the process
/// event share one transaction, so a half-saved record cannot exist.
/// </summary>
public sealed class EfPortalRecordDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    ISensitiveData sensitive,
    IAuditWriter audit,
    IProcessEventWriter events,
    ICandidateDocumentDirectory documentChecklist,
    IHealthRecordDirectory healthRecords,
    IClock clock,
    ISecretProtector protector) : IPortalRecordDirectory
{
    public Task<PortalRecordView> ReadAsync(Guid candidateId, CancellationToken cancellationToken) =>
        ReadCoreAsync(candidateId, allowBlocked: false, cancellationToken);

    public Task<PortalRecordView> ReadForHrAsync(Guid candidateId, CancellationToken cancellationToken) =>
        ReadCoreAsync(candidateId, allowBlocked: true, cancellationToken);

    private async Task<PortalRecordView> ReadCoreAsync(
        Guid candidateId, bool allowBlocked, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var candidate = await RequireCandidateAsync(candidateId, allowBlocked, cancellationToken);
        var profile = await db.CandidateProfiles
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.CandidateId == candidateId, cancellationToken);

        var photo = await PhotoAsync(profile, cancellationToken);
        var documents = await DocumentsAsync(candidateId, cancellationToken);
        var finalist = await FinalistAsync(candidateId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var documentsComplete = (await documentChecklist
            .ChecklistAsync(candidateId, cancellationToken)).Complete;
        var healthComplete = (await healthRecords.GetAsync(candidateId, cancellationToken)).Submitted;
        var contract = await ContractStateAsync(candidateId, cancellationToken);

        return ToView(
            candidate,
            profile,
            photo,
            documents,
            documentsComplete,
            healthComplete,
            finalist,
            contract.Scheduled,
            contract.Registered);
    }

    public async Task<PortalRecordView> SavePersonalAsync(
        Guid candidateId, PortalRecordCommand command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var candidate = await RequireCandidateAsync(candidateId, allowBlocked: false, cancellationToken);
        var profile = await db.CandidateProfiles
            .SingleOrDefaultAsync(row => row.CandidateId == candidateId, cancellationToken);

        if (profile is null && string.IsNullOrWhiteSpace(command.Curp))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The first save needs the CURP.",
                field: "curp");
        }

        if (profile is null && string.IsNullOrWhiteSpace(command.Nss))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The first save needs the NSS.",
                field: "nss");
        }

        var curp = string.IsNullOrWhiteSpace(command.Curp)
            ? sensitive.Reveal(profile!.CurpCiphertext)
            : command.Curp.Trim().ToUpperInvariant();
        var nss = string.IsNullOrWhiteSpace(command.Nss)
            ? sensitive.Reveal(profile!.NssCiphertext)
            : command.Nss.Trim();

        var curpHash = sensitive.Hash(curp);
        var curpCiphertext = sensitive.Protect(curp);
        var nssCiphertext = sensitive.Protect(nss);

        var data = new CandidateProfileData(
            curp,
            nss,
            command.BirthDate,
            command.Street,
            command.ExteriorNumber,
            command.InteriorNumber,
            command.Neighborhood,
            command.City,
            command.State,
            command.PostalCode,
            command.EmergencyName,
            command.EmergencyRelationship,
            command.EmergencyPhone);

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

        // V2-015. Correcting the CURP in the portal has to move the hash the sign-in compares.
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

        db.CandidateEvents.Add(new CandidateEvent
        {
            TenantId = TenantId(),
            CandidateId = candidateId,
            Kind = "record.updated",
            ActorId = null,
            Payload = new JsonObject
            {
                ["section"] = "personal",
                ["completed"] = true,
            },
        });

        await db.SaveChangesAsync(cancellationToken);

        await events.WriteAsync(
            entity: "candidate",
            entityId: candidateId,
            action: "record.updated",
            organizationId: null,
            data: new { section = "personal", completed = true },
            cancellationToken);

        var finalist = await FinalistAsync(candidateId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var savedPhoto = await PhotoAsync(profile, cancellationToken);
        var savedDocuments = await DocumentsAsync(candidateId, cancellationToken);
        var documentsComplete = (await documentChecklist
            .ChecklistAsync(candidateId, cancellationToken)).Complete;
        var healthComplete = (await healthRecords.GetAsync(candidateId, cancellationToken)).Submitted;
        var contract = await ContractStateAsync(candidateId, cancellationToken);
        return ToView(
            candidate,
            profile,
            savedPhoto,
            savedDocuments,
            documentsComplete,
            healthComplete,
            finalist,
            contract.Scheduled,
            contract.Registered);
    }

    private async Task<Candidate> RequireCandidateAsync(
        Guid candidateId, bool allowBlocked, CancellationToken cancellationToken)
    {
        var candidate = await db.Candidates
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == candidateId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.Unauthorized, "The portal record does not exist.");

        if (candidate.AnonymizedAt is not null)
        {
            throw new DomainException(ErrorCodes.Unauthorized, "The portal record does not exist.");
        }

        if (candidate.Blocked && !allowBlocked)
        {
            throw new DomainException(
                ErrorCodes.CandidateBlocked,
                "The candidate is blocked from contact.");
        }

        return candidate;
    }

    private async Task<StoredFile?> PhotoAsync(CandidateProfile? profile, CancellationToken cancellationToken) =>
        profile?.PhotoFileId is { } fileId
            ? await db.StoredFiles.AsNoTracking()
                .SingleOrDefaultAsync(file => file.Id == fileId, cancellationToken)
            : null;

    private async Task<IReadOnlyList<PortalDocumentView>> DocumentsAsync(
        Guid candidateId, CancellationToken cancellationToken)
    {
        var rows = await (
                from document in db.CandidateDocuments.AsNoTracking()
                join type in db.DocumentTypes.AsNoTracking() on document.DocumentTypeId equals type.Id
                where document.CandidateId == candidateId && document.Current
                orderby type.Name
                select new
                {
                    document.Id,
                    type.Key,
                    type.Name,
                    document.Status,
                    document.ReviewReason,
                })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new PortalDocumentView(
                row.Id,
                row.Key,
                row.Name,
                CandidateDocumentWords.ToDatabase(row.Status),
                row.ReviewReason))
            .ToList();
    }

    /// <summary>
    /// V2-063. The last finalist of the candidate is the state the portal shows, even when it was
    /// rejected: the person needs to read the answer, not to find the block missing.
    /// </summary>
    private async Task<PortalFinalistView?> FinalistAsync(
        Guid candidateId, CancellationToken cancellationToken)
    {
        var row = await (
            from finalist in db.Finalists.AsNoTracking()
            join application in db.Applications.AsNoTracking() on finalist.ApplicationId equals application.Id
            where application.CandidateId == candidateId
            orderby finalist.UpdatedAt descending, finalist.Id descending
            select new { finalist.Status, application.VacancyId, finalist.UpdatedAt })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == row.VacancyId, cancellationToken);

        return new PortalFinalistView(
            Finalist.WordOf(row.Status),
            vacancy?.TemplateSnapshot.Name ?? "Vacante",
            row.UpdatedAt);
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

    private PortalRecordView ToView(
        Candidate candidate,
        CandidateProfile? profile,
        StoredFile? photo,
        IReadOnlyList<PortalDocumentView> documents,
        bool documentsComplete,
        bool healthComplete,
        PortalFinalistView? finalist,
        bool appointmentScheduled,
        bool contractRegistered)
    {
        var personal = profile is null
            ? new PortalPersonalView(null, false, null, false, null, null, null, null, null, null, null, null, null, null, null)
            : new PortalPersonalView(
                sensitive.Mask(sensitive.Reveal(profile.CurpCiphertext)),
                true,
                sensitive.Mask(sensitive.Reveal(profile.NssCiphertext)),
                true,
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
                ProtectedText.Reveal(protector, profile.EmergencyPhone));

        var personalComplete = profile is not null;
        var photoComplete = photo is not null;

        return new PortalRecordView(
            candidate.Id,
            candidate.FullName,
            candidate.Email,
            ProtectedText.RevealNullable(protector, candidate.Phone),
            personal,
            PortalProgress.Compute(
                personalComplete,
                photoComplete,
                documentsComplete,
                healthComplete,
                appointmentScheduled,
                contractRegistered),
            PortalProgress.NextStep(
                personalComplete, photoComplete, documentsComplete, healthComplete, contractRegistered),
            Photo: photo is null
                ? null
                : new PortalPhotoView(photo.Id, photo.Mime, photo.CreatedAt),
            Documents: documents,
            Finalist: finalist);
    }

    /// <summary>V2-074. Whether the candidate has a signing appointment and a registered contract.</summary>
    private async Task<(bool Scheduled, bool Registered)> ContractStateAsync(
        Guid candidateId, CancellationToken cancellationToken)
    {
        var applicationIds = await db.Applications.AsNoTracking()
            .Where(application => application.CandidateId == candidateId)
            .Select(application => application.Id)
            .ToListAsync(cancellationToken);

        if (applicationIds.Count == 0)
        {
            return (false, false);
        }

        var registered = await db.Contracts.AsNoTracking()
            .AnyAsync(contract => applicationIds.Contains(contract.ApplicationId), cancellationToken);

        var scheduled = await db.SigningAppointments.AsNoTracking()
            .AnyAsync(
                appointment => applicationIds.Contains(appointment.ApplicationId)
                    && appointment.Status == Domain.Contracts.SigningStatus.Scheduled,
                cancellationToken);

        return (scheduled, registered);
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A portal record is read inside a tenant; none is bound.");
}
