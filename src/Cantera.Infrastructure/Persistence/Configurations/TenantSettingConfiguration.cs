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
        builder.Property(setting => setting.OfferValidityDays).HasColumnName("offer_validity_days").HasDefaultValue((short)5);
        builder.Property(setting => setting.RetentionMonths).HasColumnName("retention_months").HasDefaultValue((short)24);
        builder.Property(setting => setting.SlaBusinessDays).HasColumnName("sla_business_days").HasDefaultValue((short)5);
        builder.Property(setting => setting.ApprovalLevels).HasColumnName("approval_levels").HasDefaultValue((short)2);
        builder.Property(setting => setting.MailboxHost).HasColumnName("mailbox_host");
        builder.Property(setting => setting.MailboxPort).HasColumnName("mailbox_port");
        builder.Property(setting => setting.MailboxUser).HasColumnName("mailbox_user");
        builder.Property(setting => setting.MailboxSecretEncrypted).HasColumnName("mailbox_secret_enc");
        builder.Property(setting => setting.SmtpHost).HasColumnName("smtp_host");
        builder.Property(setting => setting.SmtpPort).HasColumnName("smtp_port");
        builder.Property(setting => setting.SmtpUser).HasColumnName("smtp_user");
        builder.Property(setting => setting.SmtpSecretEncrypted).HasColumnName("smtp_secret_enc");
        builder.Property(setting => setting.SmtpSender).HasColumnName("smtp_sender");
        builder.Property(setting => setting.SmtpReplyTo).HasColumnName("smtp_reply_to");
        builder.Property(setting => setting.StorageQuotaBytes).HasColumnName("storage_quota_bytes").HasDefaultValue(10_737_418_240L);
        builder.Property(setting => setting.BackupHour).HasColumnName("backup_hour").HasDefaultValue((short)2);
        builder.Property(setting => setting.BackupDestination).HasColumnName("backup_destination");
        builder.Property(setting => setting.OfferLetterTemplate).HasColumnName("offer_letter_template");
        builder.Property(setting => setting.OidcIssuer).HasColumnName("oidc_issuer");
        builder.Property(setting => setting.OidcClientId).HasColumnName("oidc_client_id");
        builder.Property(setting => setting.OidcSecretEncrypted).HasColumnName("oidc_secret_enc");

        builder.ToTable(table => table.HasCheckConstraint(
            "tenant_setting_approval_levels_check",
            "approval_levels between 1 and 2"));

        builder.HasOne<Tenant>()
            .WithOne()
            .HasForeignKey<TenantSetting>(setting => setting.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
