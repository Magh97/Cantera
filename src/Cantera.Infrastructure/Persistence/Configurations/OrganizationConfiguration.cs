using Cantera.Domain.Org;
using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>V2-001. One table for the internal and the client organizations of a tenant.</summary>
internal sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder.ToTable("organization", table =>
        {
            table.HasCheckConstraint("organization_kind_check", "kind in ('internal', 'client')");
            table.HasCheckConstraint(
                "organization_parent_check", "parent_organization_id is null or parent_organization_id <> id");
        });
        builder.HasKey(organization => organization.Id);

        builder.Property(organization => organization.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(organization => organization.TenantId).HasColumnName("tenant_id");
        builder.Property(organization => organization.Code).HasColumnName("code").IsRequired();
        builder.Property(organization => organization.Name).HasColumnName("name").IsRequired();
        builder.Property(organization => organization.LegalName).HasColumnName("legal_name").IsRequired();
        builder.Property(organization => organization.Rfc).HasColumnName("rfc");
        builder.Property(organization => organization.Kind).HasColumnName("kind").IsRequired();
        builder.Property(organization => organization.ParentOrganizationId).HasColumnName("parent_organization_id");
        builder.Property(organization => organization.Active).HasColumnName("active").IsRequired().HasDefaultValue(true);
        builder.Property(organization => organization.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(organization => new { organization.TenantId, organization.Code }).IsUnique();
        builder.HasIndex(organization => organization.TenantId);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(organization => organization.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Organization>()
            .WithMany()
            .HasForeignKey(organization => organization.ParentOrganizationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
