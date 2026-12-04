using Cantera.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class NotificationTemplateConfiguration : IEntityTypeConfiguration<NotificationTemplate>
{
    public void Configure(EntityTypeBuilder<NotificationTemplate> builder)
    {
        builder.ToTable("notification_template");
        builder.HasKey(template => template.Id);

        builder.Property(template => template.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(template => template.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(template => template.Key).HasColumnName("key").IsRequired();
        builder.Property(template => template.Locale).HasColumnName("locale").IsRequired().HasDefaultValue("es-MX");
        builder.Property(template => template.Subject).HasColumnName("subject").IsRequired();
        builder.Property(template => template.Body).HasColumnName("body").IsRequired();
        builder.Property(template => template.Active).HasColumnName("active").HasDefaultValue(true);

        builder.HasIndex(template => new { template.TenantId, template.Key, template.Locale }).IsUnique();
    }
}
