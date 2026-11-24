using Cantera.Domain.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_log");
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entry => entry.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(entry => entry.ActorId).HasColumnName("actor_id");
        builder.Property(entry => entry.ActorRole).HasColumnName("actor_role");
        builder.Property(entry => entry.Entity).HasColumnName("entity").IsRequired();
        builder.Property(entry => entry.EntityId).HasColumnName("entity_id");
        builder.Property(entry => entry.Action).HasColumnName("action").IsRequired();
        builder.Property(entry => entry.Before).HasColumnName("before").HasColumnType("jsonb");
        builder.Property(entry => entry.After).HasColumnName("after").HasColumnType("jsonb");
        builder.Property(entry => entry.Reason).HasColumnName("reason");
        builder.Property(entry => entry.Ip).HasColumnName("ip").HasColumnType("inet");
        builder.Property(entry => entry.CorrelationId).HasColumnName("correlation_id").IsRequired();
        builder.Property(entry => entry.OccurredAt).HasColumnName("occurred_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        builder.HasIndex(entry => new { entry.TenantId, entry.OccurredAt });
        builder.HasIndex(entry => new { entry.Entity, entry.EntityId });
    }
}
