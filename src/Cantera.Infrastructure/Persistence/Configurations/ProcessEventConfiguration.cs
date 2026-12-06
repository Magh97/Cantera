using Cantera.Domain.Audit;
using Cantera.Domain.Org;
using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>V2-010. The normalized timeline: append-only, indexed by tenant and entity.</summary>
internal sealed class ProcessEventConfiguration : IEntityTypeConfiguration<ProcessEvent>
{
    public void Configure(EntityTypeBuilder<ProcessEvent> builder)
    {
        builder.ToTable("process_event");
        builder.HasKey(processEvent => processEvent.Id);

        builder.Property(processEvent => processEvent.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(processEvent => processEvent.TenantId).HasColumnName("tenant_id");
        builder.Property(processEvent => processEvent.OrganizationId).HasColumnName("organization_id");
        builder.Property(processEvent => processEvent.Entity).HasColumnName("entity").IsRequired();
        builder.Property(processEvent => processEvent.EntityId).HasColumnName("entity_id");
        builder.Property(processEvent => processEvent.Action).HasColumnName("action").IsRequired();
        builder.Property(processEvent => processEvent.ActorId).HasColumnName("actor_id");
        builder.Property(processEvent => processEvent.ActorRole).HasColumnName("actor_role");
        builder.Property(processEvent => processEvent.Data).HasColumnName("data").HasColumnType("jsonb");
        builder.Property(processEvent => processEvent.CorrelationId).HasColumnName("correlation_id").IsRequired();
        builder.Property(processEvent => processEvent.OccurredAt).HasColumnName("occurred_at").IsRequired();

        builder.HasIndex(processEvent => new { processEvent.TenantId, processEvent.OccurredAt });
        builder.HasIndex(processEvent => new { processEvent.TenantId, processEvent.Entity, processEvent.EntityId, processEvent.OccurredAt });
        builder.HasIndex(processEvent => new { processEvent.TenantId, processEvent.OrganizationId, processEvent.OccurredAt });

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(processEvent => processEvent.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Organization>()
            .WithMany()
            .HasForeignKey(processEvent => processEvent.OrganizationId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
