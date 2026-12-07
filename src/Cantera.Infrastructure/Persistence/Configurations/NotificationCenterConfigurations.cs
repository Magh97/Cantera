using Cantera.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class InAppNotificationConfiguration : IEntityTypeConfiguration<InAppNotification>
{
    public void Configure(EntityTypeBuilder<InAppNotification> builder)
    {
        builder.ToTable("in_app_notification");
        builder.HasKey(notice => notice.Id);

        builder.Property(notice => notice.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(notice => notice.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(notice => notice.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(notice => notice.TemplateKey).HasColumnName("template_key").IsRequired();
        builder.Property(notice => notice.SubjectRef).HasColumnName("subject_ref");
        builder.Property(notice => notice.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();
        builder.Property(notice => notice.ReadAt).HasColumnName("read_at");

        builder.HasIndex(notice => new { notice.UserId, notice.ReadAt })
            .HasDatabaseName("in_app_notification_inbox");

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(notice => notice.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class NotificationEventConfiguration : IEntityTypeConfiguration<NotificationEvent>
{
    public void Configure(EntityTypeBuilder<NotificationEvent> builder)
    {
        builder.ToTable("notification_event");
        builder.HasKey(row => row.Id);

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(row => row.Key).HasColumnName("key").IsRequired();
        builder.Property(row => row.Label).HasColumnName("label").IsRequired();
        builder.Property(row => row.GroupName).HasColumnName("group_name").IsRequired();
        builder.Property(row => row.InApp).HasColumnName("in_app").HasDefaultValue(true);
        builder.Property(row => row.Email).HasColumnName("email").HasDefaultValue(true);
        builder.Property(row => row.Active).HasColumnName("active").HasDefaultValue(true);
        builder.Property(row => row.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(row => new { row.TenantId, row.Key })
            .IsUnique()
            .HasDatabaseName("notification_event_key");
    }
}
