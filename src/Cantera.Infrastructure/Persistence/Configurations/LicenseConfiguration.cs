using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class LicenseConfiguration : IEntityTypeConfiguration<License>
{
    public void Configure(EntityTypeBuilder<License> builder)
    {
        builder.ToTable("license");
        builder.HasKey(license => license.Id);

        builder.Property(license => license.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(license => license.TenantId).HasColumnName("tenant_id");
        builder.Property(license => license.LicenseKey).HasColumnName("license_key");
        builder.Property(license => license.Seats).HasColumnName("seats");
        builder.Property(license => license.IssuedAt).HasColumnName("issued_at");
        builder.Property(license => license.ExpiresAt).HasColumnName("expires_at");
        builder.Property(license => license.Signature).HasColumnName("signature");
        builder.Property(license => license.ActivatedAt).HasColumnName("activated_at");

        builder.HasIndex(license => license.TenantId).IsUnique();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(license => license.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
