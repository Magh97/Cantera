using Cantera.Domain.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class ClientSubmissionConfiguration : IEntityTypeConfiguration<ClientSubmission>
{
    public void Configure(EntityTypeBuilder<ClientSubmission> builder)
    {
        builder.ToTable("client_submission");
        builder.HasKey(submission => submission.Id);

        builder.Property(submission => submission.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(submission => submission.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(submission => submission.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(submission => submission.OrganizationId).HasColumnName("organization_id").IsRequired();
        builder.Property(submission => submission.SentBy).HasColumnName("sent_by").IsRequired();
        builder.Property(submission => submission.SentAt).HasColumnName("sent_at").IsRequired();
        builder.Property(submission => submission.RespondedBy).HasColumnName("responded_by");
        builder.Property(submission => submission.RespondedAt).HasColumnName("responded_at");
        builder.Property(submission => submission.Reason).HasColumnName("reason");
        builder.Property(submission => submission.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(submission => submission.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.Property(submission => submission.Status)
            .HasColumnName("status")
            .HasConversion(
                status => ClientSubmission.WordOf(status),
                value => ClientSubmission.StatusFrom(value))
            .HasDefaultValue(ClientSubmissionStatus.Sent);

        builder.HasIndex(submission => new { submission.ApplicationId, submission.OrganizationId })
            .IsUnique()
            .HasFilter("status = 'sent'")
            .HasDatabaseName("client_submission_one_sent");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "client_submission_status_check",
                "status in ('sent','accepted','rejected','withdrawn')");
        });

        builder.HasOne<Domain.Pipeline.CandidateApplication>()
            .WithMany()
            .HasForeignKey(submission => submission.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Domain.Org.Organization>()
            .WithMany()
            .HasForeignKey(submission => submission.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(submission => submission.SentBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
