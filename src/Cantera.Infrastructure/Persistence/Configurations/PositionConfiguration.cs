using Cantera.Domain.Org;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class PositionConfiguration : IEntityTypeConfiguration<Position>
{
    public void Configure(EntityTypeBuilder<Position> builder)
    {
        builder.ToTable("position");
        builder.HasKey(position => position.Id);

        builder.Property(position => position.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(position => position.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(position => position.UnitId).HasColumnName("unit_id").IsRequired();
        builder.Property(position => position.Code).HasColumnName("code").IsRequired();
        builder.Property(position => position.Title).HasColumnName("title").IsRequired();
        builder.Property(position => position.ParentPositionId).HasColumnName("parent_position_id");
        builder.Property(position => position.SingleHeadcount).HasColumnName("single_headcount").HasDefaultValue(true);
        builder.Property(position => position.Active).HasColumnName("active").HasDefaultValue(true);

        builder.HasIndex(position => new { position.TenantId, position.Code }).IsUnique();
        builder.HasIndex(position => new { position.TenantId, position.UnitId });
        builder.HasIndex(position => new { position.TenantId, position.ParentPositionId });

        builder.HasOne<OrgUnit>()
            .WithMany()
            .HasForeignKey(position => position.UnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Position>()
            .WithMany()
            .HasForeignKey(position => position.ParentPositionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
