using Cantera.Domain.Iam;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class UserAccountConfiguration : IEntityTypeConfiguration<UserAccount>
{
    public void Configure(EntityTypeBuilder<UserAccount> builder)
    {
        builder.ToTable("user_account");
        builder.HasKey(user => user.Id);

        builder.Property(user => user.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(user => user.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(user => user.Email).HasColumnName("email").IsRequired();
        builder.Property(user => user.FullName).HasColumnName("full_name").IsRequired();
        builder.Property(user => user.PasswordHash).HasColumnName("password_hash");
        builder.Property(user => user.ExternalSubject).HasColumnName("external_subject");
        builder.Property(user => user.MfaSecretEncrypted).HasColumnName("mfa_secret_enc");
        builder.Property(user => user.FailedAttempts).HasColumnName("failed_attempts");
        builder.Property(user => user.LockedUntil).HasColumnName("locked_until");
        builder.Property(user => user.MustChangePassword).HasColumnName("must_change_password");
        builder.Property(user => user.Active).HasColumnName("active");
        builder.Property(user => user.CreatedAt).HasColumnName("created_at");
    }
}
