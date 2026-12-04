using Cantera.Domain.Candidates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>The schema's words for the receipts, resolved through a method because a switch cannot live in an expression tree.</summary>
internal static class IntakeWords
{
    public static string ToDatabase(IntakeStatus status) => status switch
    {
        IntakeStatus.Unrouted => "unrouted",
        IntakeStatus.Routed => "routed",
        IntakeStatus.Rejected => "rejected",
        _ => "duplicate",
    };

    public static IntakeStatus FromDatabase(string value) => value switch
    {
        "unrouted" => IntakeStatus.Unrouted,
        "routed" => IntakeStatus.Routed,
        "rejected" => IntakeStatus.Rejected,
        _ => IntakeStatus.Duplicate,
    };
}

internal sealed class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    public void Configure(EntityTypeBuilder<StoredFile> builder)
    {
        builder.ToTable("stored_file");
        builder.HasKey(file => file.Id);

        builder.Property(file => file.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(file => file.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(file => file.StorageKey).HasColumnName("storage_key").IsRequired();
        builder.Property(file => file.Sha256).HasColumnName("sha256").IsRequired();
        builder.Property(file => file.SizeBytes).HasColumnName("size_bytes").IsRequired();
        builder.Property(file => file.Mime).HasColumnName("mime").IsRequired();
        builder.Property(file => file.OriginalName).HasColumnName("original_name").IsRequired();
        builder.Property(file => file.UploadedBy).HasColumnName("uploaded_by");
        builder.Property(file => file.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        // CVS-03: the hash is the identity of the content, so the same file cannot be stored twice.
        builder.HasIndex(file => new { file.TenantId, file.Sha256 })
            .IsUnique()
            .HasDatabaseName("stored_file_content");

        builder.ToTable(table =>
            table.HasCheckConstraint("stored_file_size_check", "size_bytes <= 15728640"));

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(file => file.UploadedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class IntakeConfiguration : IEntityTypeConfiguration<Intake>
{
    public void Configure(EntityTypeBuilder<Intake> builder)
    {
        builder.ToTable("intake");
        builder.HasKey(intake => intake.Id);

        builder.Property(intake => intake.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(intake => intake.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(intake => intake.MessageId).HasColumnName("message_id");
        builder.Property(intake => intake.FromAddress).HasColumnName("from_address").IsRequired();
        builder.Property(intake => intake.Subject).HasColumnName("subject");
        builder.Property(intake => intake.ReceivedAt).HasColumnName("received_at").IsRequired();
        builder.Property(intake => intake.FileId).HasColumnName("file_id").IsRequired();
        builder.Property(intake => intake.RejectionReason).HasColumnName("rejection_reason");
        builder.Property(intake => intake.VacancyId).HasColumnName("vacancy_id");
        builder.Property(intake => intake.SourceChannelId).HasColumnName("source_channel_id");
        builder.Property(intake => intake.CandidateId).HasColumnName("candidate_id");

        builder.Property(intake => intake.Status)
            .HasColumnName("status")
            .HasConversion(
                status => IntakeWords.ToDatabase(status),
                value => IntakeWords.FromDatabase(value))
            .HasDefaultValue(IntakeStatus.Unrouted);

        // CVS-08: the message is unique per tenant, and a manual upload has no message to collide
        // with — Postgres leaves every null out of a unique index.
        builder.HasIndex(intake => new { intake.TenantId, intake.MessageId })
            .IsUnique()
            .HasDatabaseName("intake_message");

        // The queue: receipts without a candidate, oldest first.
        builder.HasIndex(intake => new { intake.TenantId, intake.Status, intake.ReceivedAt })
            .HasDatabaseName("intake_queue");

        builder.ToTable(table =>
            table.HasCheckConstraint(
                "intake_status_check",
                "status in ('unrouted','routed','rejected','duplicate')"));

        builder.HasOne<StoredFile>()
            .WithMany()
            .HasForeignKey(intake => intake.FileId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Vacancies.Vacancy>()
            .WithMany()
            .HasForeignKey(intake => intake.VacancyId)
            .OnDelete(DeleteBehavior.Restrict);

        // The candidate this receipt became. The column waited in T-049 for the table; the
        // constraint arrives with it, which is the order the schema can actually be built in.
        builder.HasOne<Candidate>()
            .WithMany()
            .HasForeignKey(intake => intake.CandidateId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Catalogs.PublicationChannel>()
            .WithMany()
            .HasForeignKey(intake => intake.SourceChannelId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
