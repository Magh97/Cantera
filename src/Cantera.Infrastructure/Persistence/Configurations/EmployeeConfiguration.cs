using Cantera.Domain.Org;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("employee");
        builder.HasKey(employee => employee.Id);

        builder.Property(employee => employee.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(employee => employee.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(employee => employee.EmployeeNumber).HasColumnName("employee_number").IsRequired();
        builder.Property(employee => employee.FullName).HasColumnName("full_name").IsRequired();
        builder.Property(employee => employee.WorkEmail).HasColumnName("work_email");
        builder.Property(employee => employee.PositionId).HasColumnName("position_id").IsRequired();
        builder.Property(employee => employee.UnitId).HasColumnName("unit_id").IsRequired();
        builder.Property(employee => employee.ManagerId).HasColumnName("manager_id");
        builder.Property(employee => employee.HireDate).HasColumnName("hire_date").IsRequired();
        builder.Property(employee => employee.TerminationDate).HasColumnName("termination_date");
        builder.Property(employee => employee.TerminationReason).HasColumnName("termination_reason");
        builder.Property(employee => employee.ScheduledTerminationDate).HasColumnName("scheduled_termination_date");
        builder.Property(employee => employee.ScheduledTerminationReason).HasColumnName("scheduled_termination_reason");
        builder.Property(employee => employee.ScheduledTerminationKind)
            .HasColumnName("scheduled_termination_type")
            .HasConversion(
                kind => kind == null ? null : kind == TerminationKind.Voluntary ? "voluntary" : "involuntary",
                value => value == null
                    ? (TerminationKind?)null
                    : value == "voluntary" ? TerminationKind.Voluntary : TerminationKind.Involuntary);
        builder.Property(employee => employee.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        // The database keeps the words the schema declares, not the enum names.
        builder.Property(employee => employee.Status)
            .HasColumnName("status")
            .HasConversion(
                status => status == EmployeeStatus.Active ? "active" : "terminated",
                value => value == "active" ? EmployeeStatus.Active : EmployeeStatus.Terminated)
            .HasDefaultValue(EmployeeStatus.Active);

        builder.Property(employee => employee.TerminationKind)
            .HasColumnName("termination_type")
            .HasConversion(
                kind => kind == TerminationKind.Voluntary ? "voluntary" : "involuntary",
                value => value == "voluntary" ? TerminationKind.Voluntary : TerminationKind.Involuntary);

        builder.HasIndex(employee => new { employee.TenantId, employee.EmployeeNumber }).IsUnique();

        // ORG-09 and REQ-05 recognize an account as a person through this email, so two employees
        // sharing one are two people the product cannot tell apart: an approval would go to
        // whichever row the query returned first.
        builder.HasIndex(employee => new { employee.TenantId, employee.WorkEmail })
            .IsUnique()
            .HasFilter("work_email is not null")
            .HasDatabaseName("employee_work_email");

        // Named as SCHEMA.md section 4 names them: each one answers a query that exists.
        builder.HasIndex(employee => new { employee.TenantId, employee.PositionId })
            .HasDatabaseName("employee_active_by_position")
            .HasFilter("status = 'active'");
        builder.HasIndex(employee => new { employee.TenantId, employee.ManagerId })
            .HasDatabaseName("employee_manager");
        builder.HasIndex(employee => new { employee.TenantId, employee.TerminationDate })
            .HasDatabaseName("employee_termination");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("employee_status_check", "status in ('active','terminated')");
            table.HasCheckConstraint("employee_termination_type_check", "termination_type in ('voluntary','involuntary')");
            table.HasCheckConstraint(
                "employee_termination_coherent",
                "(status = 'terminated') = (termination_type is not null and termination_date is not null)");
            table.HasCheckConstraint(
                "employee_termination_after_hire",
                "termination_date is null or termination_date >= hire_date");
        });

        builder.HasOne<Position>()
            .WithMany()
            .HasForeignKey(employee => employee.PositionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrgUnit>()
            .WithMany()
            .HasForeignKey(employee => employee.UnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(employee => employee.ManagerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
