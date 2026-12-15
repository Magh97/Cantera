using Cantera.Domain.Iam;
using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>
/// G3. Pending and decided destructive-action requests. The partial unique index that keeps one
/// pending request per action and target is added in the migration: EF Core cannot express a
/// filtered unique index through the entity configuration.
/// </summary>
internal sealed class AdminActionApprovalConfiguration : IEntityTypeConfiguration<AdminActionApproval>
{
    public void Configure(EntityTypeBuilder<AdminActionApproval> builder)
    {
        builder.ToTable("admin_approval");
        builder.HasKey(approval => approval.Id);

        builder.Property(approval => approval.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(approval => approval.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(approval => approval.Action).HasColumnName("action").HasMaxLength(40).IsRequired();
        builder.Property(approval => approval.TargetId).HasColumnName("target_id").IsRequired();
        builder.Property(approval => approval.Reason).HasColumnName("reason");
        builder.Property(approval => approval.RequestedBy).HasColumnName("requested_by").IsRequired();
        builder.Property(approval => approval.RequestedAt).HasColumnName("requested_at").IsRequired();
        builder.Property(approval => approval.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
        builder.Property(approval => approval.DecidedBy).HasColumnName("decided_by");
        builder.Property(approval => approval.DecidedAt).HasColumnName("decided_at");
        builder.Property(approval => approval.DecisionReason).HasColumnName("decision_reason");

        builder.HasIndex(approval => new { approval.TenantId, approval.Status, approval.RequestedAt });
        builder.HasIndex(approval => new { approval.TenantId, approval.Action, approval.TargetId, approval.Status });

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(approval => approval.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(approval => approval.RequestedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(approval => approval.DecidedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
