using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("tenant");
        builder.HasKey(tenant => tenant.Id);

        builder.Property(tenant => tenant.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(tenant => tenant.Slug).HasColumnName("slug").IsRequired();
        builder.Property(tenant => tenant.LegalName).HasColumnName("legal_name").IsRequired();
        builder.Property(tenant => tenant.Rfc).HasColumnName("rfc");
        builder.Property(tenant => tenant.Address).HasColumnName("address");
        builder.Property(tenant => tenant.Phone).HasColumnName("phone");
        builder.Property(tenant => tenant.Timezone).HasColumnName("timezone").IsRequired().HasDefaultValue("America/Mexico_City");
        builder.Property(tenant => tenant.Currency).HasColumnName("currency").HasMaxLength(3).IsFixedLength().IsRequired().HasDefaultValue("MXN");
        builder.Property(tenant => tenant.LogoKey).HasColumnName("logo_key");
        builder.Property(tenant => tenant.Active).HasColumnName("active").IsRequired().HasDefaultValue(true);
        builder.Property(tenant => tenant.CreatedAt).HasColumnName("created_at").IsRequired().HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        builder.HasIndex(tenant => tenant.Slug).IsUnique();
    }
}
