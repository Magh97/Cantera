using System.Text.Json;
using System.Text.Json.Nodes;
using Cantera.Domain.Candidates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class CandidateConfiguration : IEntityTypeConfiguration<Candidate>
{
    public void Configure(EntityTypeBuilder<Candidate> builder)
    {
        builder.ToTable("candidate");
        builder.HasKey(candidate => candidate.Id);

        builder.Property(candidate => candidate.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(candidate => candidate.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(candidate => candidate.FullName).HasColumnName("full_name").IsRequired();
        builder.Property(candidate => candidate.Email).HasColumnName("email").IsRequired();
        builder.Property(candidate => candidate.Phone).HasColumnName("phone");
        builder.Property(candidate => candidate.SourceChannelId).HasColumnName("source_channel_id");
        builder.Property(candidate => candidate.Blocked).HasColumnName("blocked").HasDefaultValue(false);
        builder.Property(candidate => candidate.AnonymizedAt).HasColumnName("anonymized_at");
        builder.Property(candidate => candidate.LastActivityAt).HasColumnName("last_activity_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();
        builder.Property(candidate => candidate.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        // CAN-02. One living record per address: two candidates with the same email are one person
        // the recruiter cannot tell apart. Anonymised rows are left out — the address they had is
        // free again, which is exactly what erasure means — and their synthetic replacement is
        // unique anyway.
        builder.HasIndex(candidate => new { candidate.TenantId, candidate.Email })
            .IsUnique()
            .HasFilter("anonymized_at is null")
            .HasDatabaseName("candidate_email");

        builder.HasOne<Domain.Catalogs.PublicationChannel>()
            .WithMany()
            .HasForeignKey(candidate => candidate.SourceChannelId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CandidateConsentConfiguration : IEntityTypeConfiguration<CandidateConsent>
{
    public void Configure(EntityTypeBuilder<CandidateConsent> builder)
    {
        builder.ToTable("candidate_consent");
        builder.HasKey(consent => consent.Id);

        builder.Property(consent => consent.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(consent => consent.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(consent => consent.CandidateId).HasColumnName("candidate_id").IsRequired();
        builder.Property(consent => consent.NoticeVersion).HasColumnName("notice_version").IsRequired();
        builder.Property(consent => consent.AcceptedAt).HasColumnName("accepted_at").IsRequired();
        builder.Property(consent => consent.Evidence).HasColumnName("evidence").IsRequired();

        // CAN-04. A version is accepted once. Accepting it again is the same consent and does not
        // become a second row that makes the record look like it was asked twice.
        builder.HasIndex(consent => new { consent.CandidateId, consent.NoticeVersion })
            .IsUnique()
            .HasDatabaseName("candidate_consent_version");

        builder.HasOne<Candidate>()
            .WithMany()
            .HasForeignKey(consent => consent.CandidateId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CandidateEventConfiguration : IEntityTypeConfiguration<CandidateEvent>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<CandidateEvent> builder)
    {
        builder.ToTable("candidate_event");
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entry => entry.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(entry => entry.CandidateId).HasColumnName("candidate_id").IsRequired();
        builder.Property(entry => entry.Kind).HasColumnName("kind").IsRequired();
        builder.Property(entry => entry.ActorId).HasColumnName("actor_id");
        builder.Property(entry => entry.OccurredAt).HasColumnName("occurred_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        // The payload is jsonb because each kind carries what it needs, and the database is the
        // one place that reads it without a table per event shape.
        builder.Property(entry => entry.Payload)
            .HasColumnName("payload")
            .HasColumnType("jsonb")
            .HasConversion(PayloadConverter, PayloadComparer)
            .HasDefaultValueSql("'{}'::jsonb")
            .IsRequired();

        builder.HasIndex(entry => new { entry.TenantId, entry.CandidateId, entry.OccurredAt })
            .HasDatabaseName("candidate_event_timeline");

        builder.HasOne<Candidate>()
            .WithMany()
            .HasForeignKey(entry => entry.CandidateId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(entry => entry.ActorId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static readonly ValueConverter<JsonObject, string> PayloadConverter = new(
        payload => payload.ToJsonString(Json),
        json => JsonNode.Parse(json) as JsonObject ?? new JsonObject());

    private static readonly ValueComparer<JsonObject> PayloadComparer = new(
        (left, right) => left!.ToJsonString(Json) == right!.ToJsonString(Json),
        payload => payload.ToJsonString(Json).GetHashCode(),
        payload => JsonNode.Parse(payload.ToJsonString(Json)) as JsonObject ?? new JsonObject());
}

/// <summary>V2-011. One profile per candidate; the hash and the ciphertexts are the only copies.</summary>
internal sealed class CandidateProfileConfiguration : IEntityTypeConfiguration<CandidateProfile>
{
    public void Configure(EntityTypeBuilder<CandidateProfile> builder)
    {
        builder.ToTable("candidate_profile");
        builder.HasKey(profile => profile.Id);

        builder.Property(profile => profile.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(profile => profile.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(profile => profile.CandidateId).HasColumnName("candidate_id").IsRequired();
        builder.Property(profile => profile.CurpHash).HasColumnName("curp_hash").HasMaxLength(64).IsRequired();
        builder.Property(profile => profile.CurpCiphertext).HasColumnName("curp_ciphertext").IsRequired();
        builder.Property(profile => profile.NssCiphertext).HasColumnName("nss_ciphertext").IsRequired();
        builder.Property(profile => profile.BirthDate).HasColumnName("birth_date").IsRequired();
        builder.Property(profile => profile.PhotoFileId).HasColumnName("photo_file_id");
        builder.Property(profile => profile.Street).HasColumnName("street").IsRequired();
        builder.Property(profile => profile.ExteriorNumber).HasColumnName("exterior_number").IsRequired();
        builder.Property(profile => profile.InteriorNumber).HasColumnName("interior_number");
        builder.Property(profile => profile.Neighborhood).HasColumnName("neighborhood").IsRequired();
        builder.Property(profile => profile.City).HasColumnName("city").IsRequired();
        builder.Property(profile => profile.State).HasColumnName("state").IsRequired();
        builder.Property(profile => profile.PostalCode).HasColumnName("postal_code").HasMaxLength(5).IsRequired();
        builder.Property(profile => profile.EmergencyName).HasColumnName("emergency_name").IsRequired();
        builder.Property(profile => profile.EmergencyRelationship).HasColumnName("emergency_relationship").IsRequired();
        builder.Property(profile => profile.EmergencyPhone).HasColumnName("emergency_phone").IsRequired();
        builder.Property(profile => profile.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(profile => profile.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(profile => profile.CandidateId).IsUnique();
        builder.HasIndex(profile => new { profile.TenantId, profile.CurpHash });

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(profile => profile.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Candidate>()
            .WithMany()
            .HasForeignKey(profile => profile.CandidateId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<StoredFile>()
            .WithMany()
            .HasForeignKey(profile => profile.PhotoFileId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

/// <summary>V2-012. One access per candidate: the public id, the CURP hash and the lock state.</summary>
internal sealed class CandidatePortalIdentityConfiguration : IEntityTypeConfiguration<CandidatePortalIdentity>
{
    public void Configure(EntityTypeBuilder<CandidatePortalIdentity> builder)
    {
        builder.ToTable("candidate_portal_identity");
        builder.HasKey(identity => identity.Id);

        builder.Property(identity => identity.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(identity => identity.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(identity => identity.CandidateId).HasColumnName("candidate_id").IsRequired();
        builder.Property(identity => identity.AccessId).HasColumnName("access_id").IsRequired();
        builder.Property(identity => identity.CurpHash).HasColumnName("curp_hash").HasMaxLength(64);
        builder.Property(identity => identity.ExpiresAt).HasColumnName("expires_at").IsRequired();
        builder.Property(identity => identity.Attempts).HasColumnName("attempts").IsRequired();
        builder.Property(identity => identity.LockedUntil).HasColumnName("locked_until");
        builder.Property(identity => identity.LastAccessAt).HasColumnName("last_access_at");
        builder.Property(identity => identity.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(identity => identity.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(identity => identity.CandidateId).IsUnique();
        builder.HasIndex(identity => new { identity.TenantId, identity.AccessId }).IsUnique();

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(identity => identity.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Candidate>()
            .WithMany()
            .HasForeignKey(identity => identity.CandidateId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>V2-017. One current version per candidate and type; the rest is history.</summary>
internal sealed class CandidateDocumentConfiguration : IEntityTypeConfiguration<CandidateDocument>
{
    public void Configure(EntityTypeBuilder<CandidateDocument> builder)
    {
        builder.ToTable("candidate_document");
        builder.HasKey(document => document.Id);

        builder.Property(document => document.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(document => document.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(document => document.CandidateId).HasColumnName("candidate_id").IsRequired();
        builder.Property(document => document.DocumentTypeId).HasColumnName("document_type_id").IsRequired();
        builder.Property(document => document.FileId).HasColumnName("file_id").IsRequired();
        builder.Property(document => document.Version).HasColumnName("version").IsRequired();
        builder.Property(document => document.Status)
            .HasColumnName("status")
            .HasConversion(
                status => CandidateDocumentWords.ToDatabase(status),
                value => CandidateDocumentWords.FromDatabase(value))
            .IsRequired();
        builder.Property(document => document.ReviewReason).HasColumnName("review_reason");
        builder.Property(document => document.ReviewedBy).HasColumnName("reviewed_by");
        builder.Property(document => document.ReviewedAt).HasColumnName("reviewed_at");
        builder.Property(document => document.Current).HasColumnName("current").IsRequired().HasDefaultValue(true);
        builder.Property(document => document.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(document => new { document.CandidateId, document.DocumentTypeId })
            .IsUnique()
            .HasFilter("current")
            .HasDatabaseName("candidate_document_current");
        builder.HasIndex(document => new { document.TenantId, document.CandidateId });

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(document => document.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Candidate>()
            .WithMany()
            .HasForeignKey(document => document.CandidateId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Domain.Catalogs.DocumentType>()
            .WithMany()
            .HasForeignKey(document => document.DocumentTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<StoredFile>()
            .WithMany()
            .HasForeignKey(document => document.FileId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(document => document.ReviewedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
