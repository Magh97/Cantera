using Cantera.Domain.Org;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class OrgUnitConfiguration : IEntityTypeConfiguration<OrgUnit>
{
    public void Configure(EntityTypeBuilder<OrgUnit> builder)
    {
        builder.ToTable("org_unit");
        builder.HasKey(unit => unit.Id);

        builder.Property(unit => unit.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(unit => unit.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(unit => unit.Code).HasColumnName("code").IsRequired();
        builder.Property(unit => unit.Name).HasColumnName("name").IsRequired();
        builder.Property(unit => unit.ParentId).HasColumnName("parent_id");
        builder.Property(unit => unit.Active).HasColumnName("active").HasDefaultValue(true);

        builder.HasIndex(unit => new { unit.TenantId, unit.Code }).IsUnique();
        builder.HasIndex(unit => new { unit.TenantId, unit.ParentId });

        // Deleting a unit that still holds positions would orphan the chart; the versioned
        // answer is the soft delete in ORG-06, not a cascade.
        builder.HasOne<OrgUnit>()
            .WithMany()
            .HasForeignKey(unit => unit.ParentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
