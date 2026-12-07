using Cantera.Domain.Org;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class BusinessCalendarConfiguration : IEntityTypeConfiguration<BusinessCalendar>
{
    public void Configure(EntityTypeBuilder<BusinessCalendar> builder)
    {
        builder.ToTable("business_calendar");
        builder.HasKey(calendar => calendar.Id);

        builder.Property(calendar => calendar.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(calendar => calendar.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(calendar => calendar.OrganizationId).HasColumnName("organization_id").IsRequired();
        builder.Property(calendar => calendar.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(calendar => calendar.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(calendar => calendar.OrganizationId)
            .IsUnique()
            .HasDatabaseName("business_calendar_organization");

        builder.HasOne<Organization>()
            .WithMany()
            .HasForeignKey(calendar => calendar.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class BusinessHolidayConfiguration : IEntityTypeConfiguration<BusinessHoliday>
{
    public void Configure(EntityTypeBuilder<BusinessHoliday> builder)
    {
        builder.ToTable("business_holiday");
        builder.HasKey(holiday => holiday.Id);

        builder.Property(holiday => holiday.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(holiday => holiday.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(holiday => holiday.CalendarId).HasColumnName("calendar_id").IsRequired();
        builder.Property(holiday => holiday.Date).HasColumnName("date").IsRequired();
        builder.Property(holiday => holiday.Name).HasColumnName("name").IsRequired();

        builder.HasIndex(holiday => new { holiday.CalendarId, holiday.Date })
            .IsUnique()
            .HasDatabaseName("business_holiday_day");

        builder.HasOne<BusinessCalendar>()
            .WithMany()
            .HasForeignKey(holiday => holiday.CalendarId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
