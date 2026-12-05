using Cantera.Domain.Org;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class OrgUnitConfiguration : IEntityTypeConfiguration<OrgUnit>
{
    public void Configure(EntityTypeBuilder<OrgUnit> builder)
    {
        builder.ToTable("org_unit", table =>
            table.HasCheckConstraint(
                "org_unit_kind_check", "kind in ('direction', 'management', 'department', 'area')"));
        builder.HasKey(unit => unit.Id);

        builder.Property(unit => unit.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(unit => unit.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(unit => unit.OrganizationId).HasColumnName("organization_id");
        builder.Property(unit => unit.Code).HasColumnName("code").IsRequired();
        builder.Property(unit => unit.Name).HasColumnName("name").IsRequired();
        builder.Property(unit => unit.Kind).HasColumnName("kind").IsRequired().HasDefaultValue(OrgUnitKinds.Department);
        builder.Property(unit => unit.ManagerEmployeeId).HasColumnName("manager_employee_id");
        builder.Property(unit => unit.ParentId).HasColumnName("parent_id");
        builder.Property(unit => unit.Active).HasColumnName("active").HasDefaultValue(true);

        builder.HasIndex(unit => new { unit.TenantId, unit.Code }).IsUnique();
        builder.HasIndex(unit => new { unit.TenantId, unit.ParentId });
        builder.HasIndex(unit => unit.OrganizationId);

        // Deleting a unit that still holds positions would orphan the chart; the versioned
        // answer is the soft delete in ORG-06, not a cascade.
        builder.HasOne<OrgUnit>()
            .WithMany()
            .HasForeignKey(unit => unit.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Organization>()
            .WithMany()
            .HasForeignKey(unit => unit.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(unit => unit.ManagerEmployeeId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
