using Cantera.Domain.Iam;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("role");
        builder.HasKey(role => role.Id);

        builder.Property(role => role.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(role => role.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(role => role.Key).HasColumnName("key").IsRequired();
        builder.Property(role => role.Name).HasColumnName("name").IsRequired();
        builder.Property(role => role.Fixed).HasColumnName("fixed").HasDefaultValue(true);

        builder.HasIndex(role => new { role.TenantId, role.Key }).IsUnique();
    }
}
