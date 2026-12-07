using Cantera.Domain.Candidates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class FinalistConfiguration : IEntityTypeConfiguration<Finalist>
{
    public void Configure(EntityTypeBuilder<Finalist> builder)
    {
        builder.ToTable("finalist");
        builder.HasKey(finalist => finalist.Id);

        builder.Property(finalist => finalist.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(finalist => finalist.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(finalist => finalist.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(finalist => finalist.Status)
            .HasColumnName("status")
            .HasConversion(
                status => Finalist.WordOf(status),
                value => Finalist.StatusFrom(value))
            .HasDefaultValue(FinalistStatus.Proposed);
        builder.Property(finalist => finalist.ProposedBy).HasColumnName("proposed_by").IsRequired();
        builder.Property(finalist => finalist.ProposedAt).HasColumnName("proposed_at").IsRequired();
        builder.Property(finalist => finalist.ConfirmedBy).HasColumnName("confirmed_by");
        builder.Property(finalist => finalist.ConfirmedAt).HasColumnName("confirmed_at");
        builder.Property(finalist => finalist.ValidatedBy).HasColumnName("validated_by");
        builder.Property(finalist => finalist.ValidatedAt).HasColumnName("validated_at");
        builder.Property(finalist => finalist.RejectedBy).HasColumnName("rejected_by");
        builder.Property(finalist => finalist.RejectedAt).HasColumnName("rejected_at");
        builder.Property(finalist => finalist.RejectionReason).HasColumnName("rejection_reason");
        builder.Property(finalist => finalist.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(finalist => finalist.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(finalist => finalist.ApplicationId).IsUnique();

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "finalist_status_check",
                "status in ('proposed','confirmed','validated','rejected','contracted')");
        });

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(finalist => finalist.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Domain.Pipeline.CandidateApplication>()
            .WithMany()
            .HasForeignKey(finalist => finalist.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(finalist => finalist.ProposedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(finalist => finalist.ConfirmedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(finalist => finalist.ValidatedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(finalist => finalist.RejectedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
