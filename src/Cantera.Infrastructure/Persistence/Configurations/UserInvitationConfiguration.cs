using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>V2-005. One pending invitation, unique by token hash and scoped by tenant.</summary>
internal sealed class UserInvitationConfiguration : IEntityTypeConfiguration<UserInvitation>
{
    public void Configure(EntityTypeBuilder<UserInvitation> builder)
    {
        builder.ToTable("user_invitation");
        builder.HasKey(invitation => invitation.Id);

        builder.Property(invitation => invitation.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(invitation => invitation.TenantId).HasColumnName("tenant_id");
        builder.Property(invitation => invitation.OrganizationId).HasColumnName("organization_id");
        builder.Property(invitation => invitation.RoleId).HasColumnName("role_id");
        builder.Property(invitation => invitation.UnitId).HasColumnName("unit_id");
        builder.Property(invitation => invitation.Email).HasColumnName("email").IsRequired();
        builder.Property(invitation => invitation.TokenHash).HasColumnName("token_hash").IsRequired();
        builder.Property(invitation => invitation.ExpiresAt).HasColumnName("expires_at");
        builder.Property(invitation => invitation.AcceptedAt).HasColumnName("accepted_at");
        builder.Property(invitation => invitation.CreatedAt).HasColumnName("created_at");

        builder.HasIndex(invitation => invitation.TokenHash).IsUnique();
        builder.HasIndex(invitation => new { invitation.TenantId, invitation.Email });

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(invitation => invitation.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Organization>()
            .WithMany()
            .HasForeignKey(invitation => invitation.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(invitation => invitation.RoleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrgUnit>()
            .WithMany()
            .HasForeignKey(invitation => invitation.UnitId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
