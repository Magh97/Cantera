using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class TenantSettingConfiguration : IEntityTypeConfiguration<TenantSetting>
{
    public void Configure(EntityTypeBuilder<TenantSetting> builder)
    {
        builder.ToTable("tenant_setting");
        builder.HasKey(setting => setting.TenantId);

        builder.Property(setting => setting.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(setting => setting.OfferValidityDays).HasColumnName("offer_validity_days");
        builder.Property(setting => setting.RetentionMonths).HasColumnName("retention_months");
        builder.Property(setting => setting.SlaBusinessDays).HasColumnName("sla_business_days");
        builder.Property(setting => setting.ApprovalLevels).HasColumnName("approval_levels");
        builder.Property(setting => setting.MailboxHost).HasColumnName("mailbox_host");
        builder.Property(setting => setting.MailboxPort).HasColumnName("mailbox_port");
        builder.Property(setting => setting.MailboxUser).HasColumnName("mailbox_user");
        builder.Property(setting => setting.MailboxSecretEncrypted).HasColumnName("mailbox_secret_enc");
        builder.Property(setting => setting.SmtpHost).HasColumnName("smtp_host");
        builder.Property(setting => setting.SmtpPort).HasColumnName("smtp_port");
        builder.Property(setting => setting.SmtpUser).HasColumnName("smtp_user");
        builder.Property(setting => setting.SmtpSecretEncrypted).HasColumnName("smtp_secret_enc");
        builder.Property(setting => setting.SmtpSender).HasColumnName("smtp_sender");
        builder.Property(setting => setting.StorageQuotaBytes).HasColumnName("storage_quota_bytes");
        builder.Property(setting => setting.BackupHour).HasColumnName("backup_hour");
        builder.Property(setting => setting.BackupDestination).HasColumnName("backup_destination");

        builder.ToTable(table => table.HasCheckConstraint(
            "tenant_setting_approval_levels_check",
            "approval_levels between 1 and 2"));

        builder.HasOne<Tenant>()
            .WithOne()
            .HasForeignKey<TenantSetting>(setting => setting.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
