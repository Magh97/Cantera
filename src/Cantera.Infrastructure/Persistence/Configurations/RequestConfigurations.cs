using Cantera.Domain.Requests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>
/// Six states do not fit in the ternary the other enums use, and a switch expression is not
/// allowed inside an expression tree. The dictionaries are the mapping the schema declares.
/// </summary>
internal static class RequestWords
{
    private static readonly Dictionary<RequestStatus, string> ToDatabase = new()
    {
        [RequestStatus.Draft] = "draft",
        [RequestStatus.PendingApproval] = "pending_approval",
        [RequestStatus.Approved] = "approved",
        [RequestStatus.Rejected] = "rejected",
        [RequestStatus.Cancelled] = "cancelled",
        [RequestStatus.Filled] = "filled",
    };

    private static readonly Dictionary<string, RequestStatus> FromDatabase =
        ToDatabase.ToDictionary(pair => pair.Value, pair => pair.Key);

    public static string ToDatabaseWord(RequestStatus status) => ToDatabase[status];

    public static RequestStatus FromDatabaseWord(string value) => FromDatabase[value];
}

internal sealed class HeadcountRequestConfiguration : IEntityTypeConfiguration<HeadcountRequest>
{
    public void Configure(EntityTypeBuilder<HeadcountRequest> builder)
    {
        builder.ToTable("headcount_request");
        builder.HasKey(request => request.Id);

        builder.Property(request => request.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(request => request.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(request => request.Kind)
            .HasColumnName("kind")
            .HasConversion(
                kind => kind == RequestKind.New ? "new" : "replacement",
                value => value == "new" ? RequestKind.New : RequestKind.Replacement);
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
        builder.Property(request => request.Status)
            .HasColumnName("status")
            .HasConversion(
                status => RequestWords.ToDatabaseWord(status),
                value => RequestWords.FromDatabaseWord(value))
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
            table.HasCheckConstraint("headcount_request_kind_check", "kind in ('new','replacement')");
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

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(request => request.RequesterId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(request => request.Approvals)
            .WithOne()
            .HasForeignKey(approval => approval.RequestId)
            .OnDelete(DeleteBehavior.Cascade);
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
        builder.Property(approval => approval.ActorId).HasColumnName("actor_id").IsRequired();
        builder.Property(approval => approval.RoleAtDecision).HasColumnName("role_at_decision").IsRequired();
        builder.Property(approval => approval.DecidedAt).HasColumnName("decided_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        // One decision per level per round, and nothing to hang a second one on.
        builder.HasIndex(approval => new { approval.RequestId, approval.Round, approval.Level }).IsUnique();
        builder.HasIndex(approval => new { approval.TenantId, approval.ActorId })
            .HasDatabaseName("request_approval_actor");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("request_approval_level_check", "level in (1,2)");
            table.HasCheckConstraint("request_approval_decision_check", "decision in ('approved','rejected')");
        });

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(approval => approval.ActorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
