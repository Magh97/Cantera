using Cantera.Domain.Contracts;
using Cantera.Domain.Offers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal static class ClosingWords
{
    public static string ToDatabase(ContractType type) => type switch
    {
        ContractType.Permanent => "permanent",
        ContractType.Temporary => "temporary",
        ContractType.Internship => "internship",
        _ => "other",
    };

    public static ContractType ContractFromDatabase(string value) => value switch
    {
        "permanent" => ContractType.Permanent,
        "temporary" => ContractType.Temporary,
        "internship" => ContractType.Internship,
        _ => ContractType.Other,
    };

    public static string ToDatabase(OfferStatus status) => status switch
    {
        OfferStatus.Draft => "draft",
        OfferStatus.Extended => "extended",
        OfferStatus.Accepted => "accepted",
        OfferStatus.Declined => "declined",
        _ => "expired",
    };

    public static OfferStatus OfferFromDatabase(string value) => value switch
    {
        "draft" => OfferStatus.Draft,
        "extended" => OfferStatus.Extended,
        "accepted" => OfferStatus.Accepted,
        "declined" => OfferStatus.Declined,
        _ => OfferStatus.Expired,
    };
}

internal sealed class OfferConfiguration : IEntityTypeConfiguration<Offer>
{
    public void Configure(EntityTypeBuilder<Offer> builder)
    {
        builder.ToTable("offer");
        builder.HasKey(offer => offer.Id);

        builder.Property(offer => offer.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(offer => offer.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(offer => offer.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(offer => offer.SalaryMonthly).HasColumnName("salary_monthly").HasColumnType("numeric(19,4)").IsRequired();
        builder.Property(offer => offer.StartDate).HasColumnName("start_date").IsRequired();
        builder.Property(offer => offer.Benefits).HasColumnName("benefits");
        builder.Property(offer => offer.BandOverrideReason).HasColumnName("band_override_reason");
        builder.Property(offer => offer.ExpiresOn).HasColumnName("expires_on");
        builder.Property(offer => offer.RespondedAt).HasColumnName("responded_at");
        builder.Property(offer => offer.ResponseEvidence).HasColumnName("response_evidence");
        builder.Property(offer => offer.CreatedBy).HasColumnName("created_by").IsRequired();

        builder.Property(offer => offer.ContractType)
            .HasColumnName("contract_type")
            .HasConversion(
                type => ClosingWords.ToDatabase(type),
                value => ClosingWords.ContractFromDatabase(value));

        builder.Property(offer => offer.Status)
            .HasColumnName("status")
            .HasConversion(
                status => ClosingWords.ToDatabase(status),
                value => ClosingWords.OfferFromDatabase(value))
            .HasDefaultValue(OfferStatus.Draft);

        builder.HasIndex(offer => offer.ApplicationId)
            .IsUnique()
            .HasDatabaseName("offer_application");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "offer_contract_type_check", "contract_type in ('permanent','temporary','internship','other')");
            table.HasCheckConstraint(
                "offer_status_check", "status in ('draft','extended','accepted','declined','expired')");
            table.HasCheckConstraint("offer_salary_check", "salary_monthly > 0");
        });

        builder.HasOne<Domain.Pipeline.CandidateApplication>()
            .WithMany()
            .HasForeignKey(offer => offer.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(offer => offer.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ContractConfiguration : IEntityTypeConfiguration<Contract>
{
    public void Configure(EntityTypeBuilder<Contract> builder)
    {
        builder.ToTable("contract");
        builder.HasKey(contract => contract.Id);

        builder.Property(contract => contract.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(contract => contract.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(contract => contract.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(contract => contract.ContractTemplateId).HasColumnName("contract_template_id");
        builder.Property(contract => contract.FileId).HasColumnName("file_id").IsRequired();
        builder.Property(contract => contract.EndDate).HasColumnName("end_date");
        builder.Property(contract => contract.ContentHash).HasColumnName("content_hash").IsRequired();
        builder.Property(contract => contract.SignatureDate).HasColumnName("signature_date").IsRequired();
        builder.Property(contract => contract.SignerName).HasColumnName("signer_name").IsRequired();
        builder.Property(contract => contract.StartDate).HasColumnName("start_date").IsRequired();
        builder.Property(contract => contract.RegisteredBy).HasColumnName("registered_by").IsRequired();
        builder.Property(contract => contract.RegisteredAt).HasColumnName("registered_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        builder.Property(contract => contract.ContractType)
            .HasColumnName("contract_type")
            .HasConversion(
                type => ClosingWords.ToDatabase(type),
                value => ClosingWords.ContractFromDatabase(value));

        builder.HasIndex(contract => contract.ApplicationId)
            .IsUnique()
            .HasDatabaseName("contract_application");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "contract_type_check", "contract_type in ('permanent','temporary','internship','other')");
            table.HasCheckConstraint("contract_dates_check", "start_date >= signature_date");
            table.HasCheckConstraint(
                "contract_end_check",
                "end_date is null or (contract_type = 'temporary' and end_date > start_date)");
        });

        builder.HasOne<Domain.Pipeline.CandidateApplication>()
            .WithMany()
            .HasForeignKey(contract => contract.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ContractTemplate>()
            .WithMany()
            .HasForeignKey(contract => contract.ContractTemplateId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Candidates.StoredFile>()
            .WithMany()
            .HasForeignKey(contract => contract.FileId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(contract => contract.RegisteredBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class HiringDocumentConfiguration : IEntityTypeConfiguration<HiringDocument>
{
    public void Configure(EntityTypeBuilder<HiringDocument> builder)
    {
        builder.ToTable("hiring_document");
        builder.HasKey(document => document.Id);

        builder.Property(document => document.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(document => document.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(document => document.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(document => document.DocumentTypeId).HasColumnName("document_type_id").IsRequired();
        builder.Property(document => document.FileId).HasColumnName("file_id").IsRequired();
        builder.Property(document => document.Version).HasColumnName("version").HasDefaultValue((short)1);
        builder.Property(document => document.UploadedBy).HasColumnName("uploaded_by").IsRequired();
        builder.Property(document => document.UploadedAt).HasColumnName("uploaded_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        builder.HasIndex(document => new { document.ApplicationId, document.DocumentTypeId, document.Version })
            .IsUnique()
            .HasDatabaseName("hiring_document_version");

        builder.HasOne<Domain.Pipeline.CandidateApplication>()
            .WithMany()
            .HasForeignKey(document => document.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Domain.Catalogs.DocumentType>()
            .WithMany()
            .HasForeignKey(document => document.DocumentTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Candidates.StoredFile>()
            .WithMany()
            .HasForeignKey(document => document.FileId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(document => document.UploadedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
