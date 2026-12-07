using Cantera.Domain.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>V2-071. One scheduled signing appointment per application, with its history beside it.</summary>
internal sealed class SigningAppointmentConfiguration : IEntityTypeConfiguration<SigningAppointment>
{
    public void Configure(EntityTypeBuilder<SigningAppointment> builder)
    {
        builder.ToTable("signing_appointment");
        builder.HasKey(appointment => appointment.Id);

        builder.Property(appointment => appointment.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(appointment => appointment.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(appointment => appointment.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(appointment => appointment.ScheduledAt).HasColumnName("scheduled_at").IsRequired();
        builder.Property(appointment => appointment.DurationMin).HasColumnName("duration_min").HasDefaultValue((short)30);
        builder.Property(appointment => appointment.Place).HasColumnName("place");
        builder.Property(appointment => appointment.ChangeReason).HasColumnName("change_reason");
        builder.Property(appointment => appointment.CancelReason).HasColumnName("cancel_reason");
        builder.Property(appointment => appointment.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(appointment => appointment.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(appointment => appointment.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.Property(appointment => appointment.Status)
            .HasColumnName("status")
            .HasConversion(
                status => SigningAppointment.WordOf(status),
                value => SigningAppointment.StatusFrom(value))
            .HasDefaultValue(SigningStatus.Scheduled);

        builder.Property(appointment => appointment.Mode)
            .HasColumnName("mode")
            .HasConversion(
                mode => SigningAppointment.WordOf(mode),
                value => SigningAppointment.ModeFrom(value));

        builder.HasIndex(appointment => new { appointment.ApplicationId, appointment.Status })
            .IsUnique()
            .HasFilter("status = 'scheduled'")
            .HasDatabaseName("signing_appointment_one_scheduled");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "signing_appointment_status_check",
                "status in ('scheduled','completed','cancelled','superseded')");
            table.HasCheckConstraint(
                "signing_appointment_mode_check",
                "mode in ('in_person','phone','video')");
            table.HasCheckConstraint("signing_appointment_duration_check", "duration_min between 15 and 240");
        });

        builder.HasOne<Domain.Pipeline.CandidateApplication>()
            .WithMany()
            .HasForeignKey(appointment => appointment.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(appointment => appointment.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
