using Cantera.Domain.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>V2-069. The tenant's contract templates, one name each.</summary>
internal sealed class ContractTemplateConfiguration : IEntityTypeConfiguration<ContractTemplate>
{
    public void Configure(EntityTypeBuilder<ContractTemplate> builder)
    {
        builder.ToTable("contract_template");
        builder.HasKey(template => template.Id);

        builder.Property(template => template.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(template => template.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(template => template.Name).HasColumnName("name").IsRequired();
        builder.Property(template => template.Body).HasColumnName("body").IsRequired();
        builder.Property(template => template.Active).HasColumnName("active").HasDefaultValue(true);
        builder.Property(template => template.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(template => template.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(template => template.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.Property(template => template.ContractType)
            .HasColumnName("contract_type")
            .HasConversion(
                type => ClosingWords.ToDatabase(type),
                value => ClosingWords.ContractFromDatabase(value));

        builder.HasIndex(template => new { template.TenantId, template.Name })
            .IsUnique()
            .HasDatabaseName("contract_template_name");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "contract_template_type_check",
                "contract_type in ('permanent','temporary','internship','other')");
        });

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(template => template.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(template => template.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
