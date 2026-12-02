using Cantera.Domain.Catalogs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class DocumentTypeConfiguration : IEntityTypeConfiguration<DocumentType>
{
    public void Configure(EntityTypeBuilder<DocumentType> builder)
    {
        builder.ToTable("document_type");
        builder.HasKey(type => type.Id);

        builder.Property(type => type.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(type => type.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(type => type.Key).HasColumnName("key").IsRequired();
        builder.Property(type => type.Name).HasColumnName("name").IsRequired();
        builder.Property(type => type.IsBuiltin).HasColumnName("is_builtin").HasDefaultValue(false);
        builder.Property(type => type.RetainWithCandidate).HasColumnName("retain_with_candidate").HasDefaultValue(true);
        builder.Property(type => type.Active).HasColumnName("active").HasDefaultValue(true);

        builder.HasIndex(type => new { type.TenantId, type.Key }).IsUnique();
    }
}

internal sealed class JobTemplateDocumentConfiguration : IEntityTypeConfiguration<JobTemplateDocument>
{
    public void Configure(EntityTypeBuilder<JobTemplateDocument> builder)
    {
        builder.ToTable("job_template_document");
        builder.HasKey(document => new { document.TemplateId, document.DocumentTypeId });

        builder.Property(document => document.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(document => document.TemplateId).HasColumnName("template_id");
        builder.Property(document => document.DocumentTypeId).HasColumnName("document_type_id");
        builder.Property(document => document.Required).HasColumnName("required").HasDefaultValue(true);

        builder.HasIndex(document => new { document.TenantId, document.DocumentTypeId });

        builder.HasOne<JobTemplate>()
            .WithMany()
            .HasForeignKey(document => document.TemplateId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<DocumentType>()
            .WithMany()
            .HasForeignKey(document => document.DocumentTypeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
