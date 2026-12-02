using Cantera.Domain.Catalogs;
using Cantera.Domain.Iam;
using Cantera.Domain.Org;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class JobTemplateConfiguration : IEntityTypeConfiguration<JobTemplate>
{
    public void Configure(EntityTypeBuilder<JobTemplate> builder)
    {
        builder.ToTable("job_template");
        builder.HasKey(template => template.Id);

        builder.Property(template => template.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(template => template.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(template => template.UnitId).HasColumnName("unit_id").IsRequired();
        builder.Property(template => template.PositionId).HasColumnName("position_id").IsRequired();
        builder.Property(template => template.Name).HasColumnName("name").IsRequired();
        builder.Property(template => template.Purpose).HasColumnName("purpose").IsRequired();
        builder.Property(template => template.Description).HasColumnName("description").IsRequired();
        builder.Property(template => template.SalaryMin).HasColumnName("salary_min").HasColumnType("numeric(19,4)").IsRequired();
        builder.Property(template => template.SalaryMax).HasColumnName("salary_max").HasColumnType("numeric(19,4)").IsRequired();
        builder.Property(template => template.Version).HasColumnName("version").HasDefaultValue(1);
        builder.Property(template => template.Active).HasColumnName("active").HasDefaultValue(true);
        builder.Property(template => template.CreatedBy).HasColumnName("created_by");
        builder.Property(template => template.UpdatedBy).HasColumnName("updated_by");
        builder.Property(template => template.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("now()");

        builder.HasIndex(template => new { template.TenantId, template.Name, template.Version }).IsUnique();
        builder.HasIndex(template => new { template.TenantId, template.PositionId });

        // TPL-03: a band whose maximum is below its minimum is not a band. The database is the
        // last place this can be caught, and the only one that also catches a hand-written fix.
        builder.ToTable(table => table.HasCheckConstraint("job_template_salary_band", "salary_max >= salary_min"));

        builder.HasOne<OrgUnit>()
            .WithMany()
            .HasForeignKey(template => template.UnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Position>()
            .WithMany()
            .HasForeignKey(template => template.PositionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(template => template.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<UserAccount>()
            .WithMany()
            .HasForeignKey(template => template.UpdatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        // Responsibilities and skills are parts of the template, not records of their own:
        // deleting the template deletes them, and nothing else cascades in this schema.
        builder.HasMany(template => template.Responsibilities)
            .WithOne()
            .HasForeignKey(responsibility => responsibility.TemplateId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(template => template.Skills)
            .WithOne()
            .HasForeignKey(skill => skill.TemplateId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class JobTemplateResponsibilityConfiguration : IEntityTypeConfiguration<JobTemplateResponsibility>
{
    public void Configure(EntityTypeBuilder<JobTemplateResponsibility> builder)
    {
        builder.ToTable("job_template_responsibility");
        builder.HasKey(responsibility => responsibility.Id);

        builder.Property(responsibility => responsibility.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(responsibility => responsibility.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(responsibility => responsibility.TemplateId).HasColumnName("template_id").IsRequired();
        builder.Property(responsibility => responsibility.Position).HasColumnName("position").IsRequired();
        builder.Property(responsibility => responsibility.Text).HasColumnName("text").IsRequired();

        builder.HasIndex(responsibility => new { responsibility.TemplateId, responsibility.Position }).IsUnique();
    }
}

internal sealed class JobTemplateSkillConfiguration : IEntityTypeConfiguration<JobTemplateSkill>
{
    public void Configure(EntityTypeBuilder<JobTemplateSkill> builder)
    {
        builder.ToTable("job_template_skill");
        builder.HasKey(skill => skill.Id);

        builder.Property(skill => skill.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(skill => skill.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(skill => skill.TemplateId).HasColumnName("template_id").IsRequired();
        builder.Property(skill => skill.Name).HasColumnName("name").IsRequired();
        builder.Property(skill => skill.Required).HasColumnName("required").HasDefaultValue(true);

        // No unique index here on purpose: the schema does not declare one, and "the same skill
        // twice, one required and one optional" is a rule for the use case, not for the table.
        builder.HasIndex(skill => skill.TemplateId);
    }
}
