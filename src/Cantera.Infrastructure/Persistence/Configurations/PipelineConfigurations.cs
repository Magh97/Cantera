using Cantera.Domain.Pipeline;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>The schema's words for the pipeline, resolved through methods because switches cannot live in expression trees.</summary>
internal static class PipelineWords
{
    public static string ToDatabase(StageKind kind) => kind switch
    {
        StageKind.Active => "active",
        StageKind.Rejected => "rejected",
        _ => "withdrawn",
    };

    public static StageKind KindFromDatabase(string value) => value switch
    {
        "active" => StageKind.Active,
        "rejected" => StageKind.Rejected,
        _ => StageKind.Withdrawn,
    };

    public static string ToDatabase(ApplicationStatus status) =>
        status == ApplicationStatus.Active ? "active" : "closed";

    public static ApplicationStatus StatusFromDatabase(string value) =>
        value == "active" ? ApplicationStatus.Active : ApplicationStatus.Closed;

    public static string ScreeningToDatabase(ScreeningResult result) => result switch
    {
        ScreeningResult.Passed => "passed",
        ScreeningResult.Failed => "failed",
        _ => "unknown",
    };

    public static ScreeningResult ScreeningFromDatabase(string value) => value switch
    {
        "passed" => ScreeningResult.Passed,
        "failed" => ScreeningResult.Failed,
        _ => ScreeningResult.Unknown,
    };
}

internal sealed class PipelineStageConfiguration : IEntityTypeConfiguration<PipelineStage>
{
    public void Configure(EntityTypeBuilder<PipelineStage> builder)
    {
        builder.ToTable("pipeline_stage");
        builder.HasKey(stage => stage.Id);

        builder.Property(stage => stage.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(stage => stage.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(stage => stage.Key).HasColumnName("key").IsRequired();
        builder.Property(stage => stage.Name).HasColumnName("name").IsRequired();
        builder.Property(stage => stage.Position).HasColumnName("position").IsRequired();
        builder.Property(stage => stage.SlaDays).HasColumnName("sla_days").HasDefaultValue((short)5);

        builder.Property(stage => stage.Kind)
            .HasColumnName("kind")
            .HasConversion(
                kind => PipelineWords.ToDatabase(kind),
                value => PipelineWords.KindFromDatabase(value));

        // PIP-01. A key is the stable identity of a column and a position is its place in the
        // order; neither can be shared with another stage of the same tenant.
        builder.HasIndex(stage => new { stage.TenantId, stage.Key })
            .IsUnique()
            .HasDatabaseName("pipeline_stage_key");

        builder.HasIndex(stage => new { stage.TenantId, stage.Position })
            .IsUnique()
            .HasDatabaseName("pipeline_stage_position");

        builder.ToTable(table =>
            table.HasCheckConstraint(
                "pipeline_stage_kind_check",
                "kind in ('active','rejected','withdrawn')"));
    }
}

internal sealed class ApplicationConfiguration : IEntityTypeConfiguration<CandidateApplication>
{
    public void Configure(EntityTypeBuilder<CandidateApplication> builder)
    {
        builder.ToTable("application");
        builder.HasKey(application => application.Id);

        builder.Property(application => application.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(application => application.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(application => application.VacancyId).HasColumnName("vacancy_id").IsRequired();
        builder.Property(application => application.CandidateId).HasColumnName("candidate_id").IsRequired();
        builder.Property(application => application.CurrentStageId).HasColumnName("current_stage_id").IsRequired();
        builder.Property(application => application.PreviousStageId).HasColumnName("previous_stage_id");
        builder.Property(application => application.CurrentSince).HasColumnName("current_since").HasDefaultValueSql("now()").ValueGeneratedOnAdd();
        builder.Property(application => application.SourceChannelId).HasColumnName("source_channel_id").IsRequired();

        builder.Property(application => application.ScreeningResult)
            .HasColumnName("screening_result")
            .HasConversion(new ValueConverter<ScreeningResult, string>(
                result => PipelineWords.ScreeningToDatabase(result),
                value => PipelineWords.ScreeningFromDatabase(value)));

        builder.Property(application => application.NeedsReview)
            .HasColumnName("needs_review")
            .HasDefaultValue(false);

        builder.Property(application => application.Status)
            .HasColumnName("status")
            .HasConversion(
                status => PipelineWords.ToDatabase(status),
                value => PipelineWords.StatusFromDatabase(value))
            .HasDefaultValue(ApplicationStatus.Active);

        // A person applies once to a vacancy. A second row is a duplicate the recruiter would
        // otherwise have to reconcile by hand.
        builder.HasIndex(application => new { application.VacancyId, application.CandidateId })
            .IsUnique()
            .HasDatabaseName("application_once");

        // The pipeline view: a vacancy's applications grouped by stage, oldest first.
        builder.HasIndex(application => new { application.TenantId, application.VacancyId, application.CurrentStageId, application.CurrentSince })
            .HasDatabaseName("application_pipeline");

        // The candidate timeline and duplicate detection before creating an application.
        builder.HasIndex(application => new { application.TenantId, application.CandidateId })
            .HasDatabaseName("application_candidate");

        // Source effectiveness.
        builder.HasIndex(application => new { application.TenantId, application.SourceChannelId })
            .HasDatabaseName("application_source");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "application_screening_check",
                "screening_result in ('passed','failed','unknown')");
            table.HasCheckConstraint("application_status_check", "status in ('active','closed')");
            table.HasCheckConstraint(
                "application_move_check",
                "current_stage_id <> previous_stage_id");
        });

        builder.HasOne<Domain.Vacancies.Vacancy>()
            .WithMany()
            .HasForeignKey(application => application.VacancyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Candidates.Candidate>()
            .WithMany()
            .HasForeignKey(application => application.CandidateId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PipelineStage>()
            .WithMany()
            .HasForeignKey(application => application.CurrentStageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PipelineStage>()
            .WithMany()
            .HasForeignKey(application => application.PreviousStageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Catalogs.PublicationChannel>()
            .WithMany()
            .HasForeignKey(application => application.SourceChannelId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RejectionReasonConfiguration : IEntityTypeConfiguration<RejectionReason>
{
    public void Configure(EntityTypeBuilder<RejectionReason> builder)
    {
        builder.ToTable("rejection_reason");
        builder.HasKey(reason => reason.Id);

        builder.Property(reason => reason.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(reason => reason.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(reason => reason.Key).HasColumnName("key").IsRequired();
        builder.Property(reason => reason.Name).HasColumnName("name").IsRequired();
        builder.Property(reason => reason.Active).HasColumnName("active").HasDefaultValue(true);
        builder.Property(reason => reason.Builtin).HasColumnName("builtin").HasDefaultValue(true);

        builder.HasIndex(reason => new { reason.TenantId, reason.Key })
            .IsUnique()
            .HasDatabaseName("rejection_reason_key");
    }
}

internal sealed class StageTransitionConfiguration : IEntityTypeConfiguration<StageTransition>
{
    public void Configure(EntityTypeBuilder<StageTransition> builder)
    {
        builder.ToTable("stage_transition");
        builder.HasKey(transition => transition.Id);

        builder.Property(transition => transition.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(transition => transition.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(transition => transition.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(transition => transition.FromStageId).HasColumnName("from_stage_id");
        builder.Property(transition => transition.ToStageId).HasColumnName("to_stage_id").IsRequired();
        builder.Property(transition => transition.ActorId).HasColumnName("actor_id").IsRequired();
        builder.Property(transition => transition.ReasonCode).HasColumnName("reason_code");
        builder.Property(transition => transition.OccurredAt).HasColumnName("occurred_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        // The flow history and the time-in-stage calculation.
        builder.HasIndex(transition => new { transition.TenantId, transition.ApplicationId, transition.OccurredAt })
            .HasDatabaseName("stage_transition_history");

        builder.HasOne<CandidateApplication>()
            .WithMany()
            .HasForeignKey(transition => transition.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<PipelineStage>()
            .WithMany()
            .HasForeignKey(transition => transition.FromStageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PipelineStage>()
            .WithMany()
            .HasForeignKey(transition => transition.ToStageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(transition => transition.ActorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}