using Cantera.Domain.Iam;
using Cantera.Domain.Requests;
using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>V2-007. One active assignment per request; the filtered unique index is the rule.</summary>
internal sealed class RequestAssignmentConfiguration : IEntityTypeConfiguration<RequestAssignment>
{
    public void Configure(EntityTypeBuilder<RequestAssignment> builder)
    {
        builder.ToTable("request_assignment");
        builder.HasKey(assignment => assignment.Id);

        builder.Property(assignment => assignment.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(assignment => assignment.TenantId).HasColumnName("tenant_id");
        builder.Property(assignment => assignment.RequestId).HasColumnName("request_id");
        builder.Property(assignment => assignment.RecruiterUserId).HasColumnName("recruiter_user_id");
        builder.Property(assignment => assignment.AssignedBy).HasColumnName("assigned_by");
        builder.Property(assignment => assignment.AssignedAt).HasColumnName("assigned_at");
        builder.Property(assignment => assignment.EndedAt).HasColumnName("ended_at");
        builder.Property(assignment => assignment.Reason).HasColumnName("reason");
        builder.Property(assignment => assignment.Active).HasColumnName("active").IsRequired().HasDefaultValue(true);

        builder.HasIndex(assignment => assignment.RequestId)
            .IsUnique()
            .HasFilter("active");
        builder.HasIndex(assignment => new { assignment.TenantId, assignment.RecruiterUserId });

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(assignment => assignment.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<HeadcountRequest>()
            .WithMany()
            .HasForeignKey(assignment => assignment.RequestId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(assignment => assignment.RecruiterUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(assignment => assignment.AssignedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
