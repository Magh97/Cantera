using Cantera.Domain.Requests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

internal sealed class HeadcountRequestConfiguration : IEntityTypeConfiguration<HeadcountRequest>
{
    public void Configure(EntityTypeBuilder<HeadcountRequest> builder)
    {
        builder.ToTable("headcount_request");
        builder.HasKey(request => request.Id);

        builder.Property(request => request.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(request => request.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(request => request.Folio).HasColumnName("folio").HasMaxLength(32).IsRequired();
        builder.HasIndex(request => new { request.TenantId, request.Folio }).IsUnique();
        builder.Property(request => request.Kind)
            .HasColumnName("kind")
            .HasConversion(
                kind => KindWord(kind),
                value => KindFrom(value));
        builder.Property(request => request.UnitId).HasColumnName("unit_id").IsRequired();
        builder.Property(request => request.TemplateId).HasColumnName("template_id").IsRequired();
        builder.Property(request => request.PositionId).HasColumnName("position_id").IsRequired();
        builder.Property(request => request.Headcount).HasColumnName("headcount").HasDefaultValue((short)1);
        builder.Property(request => request.TargetStartDate).HasColumnName("target_start_date");
        builder.Property(request => request.Justification).HasColumnName("justification").IsRequired();
        builder.Property(request => request.BudgetMonthly)
            .HasColumnName("budget_monthly")
            .HasColumnType("numeric(19,4)")
            .IsRequired();
        builder.Property(request => request.FundingSource).HasColumnName("funding_source").IsRequired();
        builder.Property(request => request.ReplacesEmployeeId).HasColumnName("replaces_employee_id");
        builder.Property(request => request.OnBehalfOfEmployeeId).HasColumnName("on_behalf_of_employee_id");
        builder.Property(request => request.TemporaryEndDate).HasColumnName("temporary_end_date");
        builder.Property(request => request.ExtendsRequestId).HasColumnName("extends_request_id");
        builder.Property(request => request.TerminatesEmployeeId).HasColumnName("terminates_employee_id");
        builder.Property(request => request.TerminationDate).HasColumnName("termination_date");
        builder.Property(request => request.TerminationKind)
            .HasColumnName("termination_kind")
            .HasConversion(
                kind => kind == null ? null : kind == Domain.Org.TerminationKind.Voluntary ? "voluntary" : "involuntary",
                value => value == null
                    ? null
                    : value == "voluntary"
                        ? Domain.Org.TerminationKind.Voluntary
                        : Domain.Org.TerminationKind.Involuntary);
        builder.Property(request => request.ScheduledAt).HasColumnName("scheduled_at");
        builder.Property(request => request.SentAt).HasColumnName("sent_at");
        builder.Property(request => request.Status)
            .HasColumnName("status")
            .HasConversion(
                status => HeadcountRequest.WordOf(status),
                value => HeadcountRequest.StatusFrom(value))
            .HasDefaultValue(RequestStatus.Draft);
        builder.Property(request => request.ApprovalRound).HasColumnName("approval_round").HasDefaultValue((short)1);
        builder.Property(request => request.RequesterId).HasColumnName("requester_id").IsRequired();
        builder.Property(request => request.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        // The two indexes SCHEMA.md section 4 names: the approval inbox and the per-unit funnel.
        builder.HasIndex(request => new { request.TenantId, request.Status, request.CreatedAt })
            .HasDatabaseName("headcount_request_inbox");
        builder.HasIndex(request => new { request.TenantId, request.UnitId })
            .HasDatabaseName("headcount_request_unit");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("headcount_request_kind_check", "kind in ('new','replacement','temporary','extension','termination')");
            table.HasCheckConstraint(
                "headcount_request_termination_kind_check",
                "termination_kind is null or termination_kind in ('voluntary','involuntary')");
            table.HasCheckConstraint("headcount_request_headcount_check", "headcount between 1 and 50");
            table.HasCheckConstraint(
                "headcount_request_status_check",
                "status in ('draft','pending_approval','approved','rejected','cancelled','filled')");
            // The column-level half of the rule. The other half — that the named person actually
            // left — needs a row from another table, so a trigger enforces it.
            table.HasCheckConstraint(
                "headcount_request_replacement_names_someone",
                "kind <> 'replacement' or replaces_employee_id is not null");
            table.HasCheckConstraint(
                "headcount_request_new_names_nobody",
                "kind <> 'new' or replaces_employee_id is null");
            // Not `is distinct from`: that operator says null and null are the same value, so it
            // would forbid every request that names neither person — which is most of them. The
            // rule is "not the same person", and two empty columns are not a person at all.
            table.HasCheckConstraint(
                "headcount_request_two_employees",
                "on_behalf_of_employee_id is null or replaces_employee_id is null or on_behalf_of_employee_id <> replaces_employee_id");
        });

        builder.HasOne<Domain.Org.OrgUnit>()
            .WithMany()
            .HasForeignKey(request => request.UnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Catalogs.JobTemplate>()
            .WithMany()
            .HasForeignKey(request => request.TemplateId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Org.Position>()
            .WithMany()
            .HasForeignKey(request => request.PositionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Org.Employee>()
            .WithMany()
            .HasForeignKey(request => request.ReplacesEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Org.Employee>()
            .WithMany()
            .HasForeignKey(request => request.OnBehalfOfEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Org.Employee>()
            .WithMany()
            .HasForeignKey(request => request.TerminatesEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<HeadcountRequest>()
            .WithMany()
            .HasForeignKey(request => request.ExtendsRequestId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(request => request.RequesterId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(request => request.Approvals)
            .WithOne()
            .HasForeignKey(approval => approval.RequestId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    private static string KindWord(RequestKind kind) => kind switch
    {
        RequestKind.Replacement => "replacement",
        RequestKind.Temporary => "temporary",
        RequestKind.Extension => "extension",
        RequestKind.Termination => "termination",
        _ => "new",
    };

    private static RequestKind KindFrom(string value) => value switch
    {
        "replacement" => RequestKind.Replacement,
        "temporary" => RequestKind.Temporary,
        "extension" => RequestKind.Extension,
        "termination" => RequestKind.Termination,
        _ => RequestKind.New,
    };
}

internal sealed class RequestApproverConfiguration : IEntityTypeConfiguration<RequestApprover>
{
    public void Configure(EntityTypeBuilder<RequestApprover> builder)
    {
        builder.ToTable("request_approver");
        builder.HasKey(row => row.Id);

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(row => row.OrganizationId).HasColumnName("organization_id");
        builder.Property(row => row.UnitId).HasColumnName("unit_id");
        builder.Property(row => row.Level).HasColumnName("level").IsRequired();
        builder.Property(row => row.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(row => row.Active).HasColumnName("active").IsRequired().HasDefaultValue(true);
        builder.Property(row => row.CreatedAt).HasColumnName("created_at").IsRequired();

        // A row is unit-scoped or organization-scoped, never both and never neither.
        builder.HasIndex(row => new { row.TenantId, row.UnitId, row.Level })
            .IsUnique()
            .HasFilter("unit_id is not null")
            .HasDatabaseName("request_approver_unit_level");
        builder.HasIndex(row => new { row.TenantId, row.OrganizationId, row.Level })
            .IsUnique()
            .HasFilter("organization_id is not null")
            .HasDatabaseName("request_approver_organization_level");
        builder.HasIndex(row => new { row.TenantId, row.Level })
            .IsUnique()
            .HasFilter("unit_id is null and organization_id is null")
            .HasDatabaseName("request_approver_tenant_level");
        builder.HasIndex(row => new { row.TenantId, row.Level, row.Active });

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "request_approver_scope_check",
                "num_nonnulls(organization_id, unit_id) <= 1");
            table.HasCheckConstraint("request_approver_level_check", "level between 1 and 10");
        });

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(row => row.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Domain.Org.Organization>()
            .WithMany()
            .HasForeignKey(row => row.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Domain.Org.OrgUnit>()
            .WithMany()
            .HasForeignKey(row => row.UnitId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(row => row.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RequestApprovalConfiguration : IEntityTypeConfiguration<RequestApproval>
{
    public void Configure(EntityTypeBuilder<RequestApproval> builder)
    {
        builder.ToTable("request_approval");
        builder.HasKey(approval => approval.Id);

        builder.Property(approval => approval.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(approval => approval.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(approval => approval.RequestId).HasColumnName("request_id").IsRequired();
        builder.Property(approval => approval.Round).HasColumnName("round").IsRequired();
        builder.Property(approval => approval.Level).HasColumnName("level").IsRequired();
        builder.Property(approval => approval.Decision)
            .HasColumnName("decision")
            .HasConversion(
                decision => decision == ApprovalDecision.Approved ? "approved" : "rejected",
                value => value == "approved" ? ApprovalDecision.Approved : ApprovalDecision.Rejected);
        builder.Property(approval => approval.Reason).HasColumnName("reason");
        builder.Property(approval => approval.ActorId).HasColumnName("actor_id");
        builder.Property(approval => approval.RoleAtDecision).HasColumnName("role_at_decision").IsRequired();
        builder.Property(approval => approval.DecidedAt).HasColumnName("decided_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        // One decision per level per round, and nothing to hang a second one on.
        builder.HasIndex(approval => new { approval.RequestId, approval.Round, approval.Level }).IsUnique();
        builder.HasIndex(approval => new { approval.TenantId, approval.ActorId })
            .HasDatabaseName("request_approval_actor");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("request_approval_level_check", "level between 1 and 10");
            table.HasCheckConstraint("request_approval_decision_check", "decision in ('approved','rejected')");
        });

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(approval => approval.ActorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
