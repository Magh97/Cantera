using Cantera.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>Four states, resolved through a method because a switch cannot live in an expression tree.</summary>
internal static class NotificationWords
{
    public static string ToDatabase(NotificationStatus status) => status switch
    {
        NotificationStatus.Pending => "pending",
        NotificationStatus.Sent => "sent",
        NotificationStatus.Failed => "failed",
        _ => "skipped",
    };

    public static NotificationStatus FromDatabase(string value) => value switch
    {
        "pending" => NotificationStatus.Pending,
        "sent" => NotificationStatus.Sent,
        "failed" => NotificationStatus.Failed,
        _ => NotificationStatus.Skipped,
    };
}

internal sealed class NotificationLogConfiguration : IEntityTypeConfiguration<NotificationLog>
{
    public void Configure(EntityTypeBuilder<NotificationLog> builder)
    {
        builder.ToTable("notification_log");
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entry => entry.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(entry => entry.TemplateKey).HasColumnName("template_key").IsRequired();
        builder.Property(entry => entry.Recipient).HasColumnName("recipient").IsRequired();
        builder.Property(entry => entry.SubjectRef).HasColumnName("subject_ref");
        builder.Property(entry => entry.Status)
            .HasColumnName("status")
            .HasConversion(
                status => NotificationWords.ToDatabase(status),
                value => NotificationWords.FromDatabase(value))
            .HasDefaultValue(NotificationStatus.Pending);
        builder.Property(entry => entry.Attempts).HasColumnName("attempts").HasDefaultValue((short)0);
        builder.Property(entry => entry.ErrorDetail).HasColumnName("error_detail");
        builder.Property(entry => entry.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();
        builder.Property(entry => entry.SentAt).HasColumnName("sent_at");

        // The index SCHEMA.md section 4 names: the sender looks for pending rows, oldest first.
        builder.HasIndex(entry => new { entry.TenantId, entry.Status, entry.CreatedAt })
            .HasDatabaseName("notification_log_outbox");

        builder.ToTable(table =>
            table.HasCheckConstraint(
                "notification_log_status_check",
                "status in ('pending','sent','failed','skipped')"));
    }
}
