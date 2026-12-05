using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>V2-002. The organization scope of a user, one row per role.</summary>
internal sealed class OrganizationMembershipConfiguration : IEntityTypeConfiguration<OrganizationMembership>
{
    public void Configure(EntityTypeBuilder<OrganizationMembership> builder)
    {
        builder.ToTable("organization_membership");
        builder.HasKey(membership => membership.Id);

        builder.Property(membership => membership.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(membership => membership.TenantId).HasColumnName("tenant_id");
        builder.Property(membership => membership.OrganizationId).HasColumnName("organization_id");
        builder.Property(membership => membership.UserId).HasColumnName("user_id");
        builder.Property(membership => membership.RoleId).HasColumnName("role_id");
        builder.Property(membership => membership.Active).HasColumnName("active").IsRequired().HasDefaultValue(true);
        builder.Property(membership => membership.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(membership => new { membership.OrganizationId, membership.UserId, membership.RoleId })
            .IsUnique();
        builder.HasIndex(membership => new { membership.TenantId, membership.UserId });

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(membership => membership.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Organization>()
            .WithMany()
            .HasForeignKey(membership => membership.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(membership => membership.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(membership => membership.RoleId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
