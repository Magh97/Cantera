using Cantera.Domain.Interviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>The schema's words for interviews, resolved through methods for the expression trees.</summary>
internal static class InterviewWords
{
    public static string ToDatabase(InterviewMode mode) => mode switch
    {
        InterviewMode.InPerson => "in_person",
        InterviewMode.Phone => "phone",
        _ => "video",
    };

    public static InterviewMode ModeFromDatabase(string value) => value switch
    {
        "in_person" => InterviewMode.InPerson,
        "phone" => InterviewMode.Phone,
        _ => InterviewMode.Video,
    };

    public static string ToDatabase(InterviewStatus status) => status switch
    {
        InterviewStatus.Scheduled => "scheduled",
        InterviewStatus.Completed => "completed",
        InterviewStatus.Cancelled => "cancelled",
        _ => "no_show",
    };

    public static InterviewStatus StatusFromDatabase(string value) => value switch
    {
        "scheduled" => InterviewStatus.Scheduled,
        "completed" => InterviewStatus.Completed,
        "cancelled" => InterviewStatus.Cancelled,
        _ => InterviewStatus.NoShow,
    };

    public static string ToDatabase(Recommendation recommendation) => recommendation switch
    {
        Recommendation.Hire => "hire",
        Recommendation.NoHire => "no_hire",
        _ => "undecided",
    };

    public static Recommendation RecommendationFromDatabase(string value) => value switch
    {
        "hire" => Recommendation.Hire,
        "no_hire" => Recommendation.NoHire,
        _ => Recommendation.Undecided,
    };

    public static string ToDatabase(InterviewChange change) =>
        change == InterviewChange.Rescheduled ? "rescheduled" : "cancelled";

    public static InterviewChange ChangeFromDatabase(string value) =>
        value == "rescheduled" ? InterviewChange.Rescheduled : InterviewChange.Cancelled;
}

internal sealed class InterviewConfiguration : IEntityTypeConfiguration<Interview>
{
    public void Configure(EntityTypeBuilder<Interview> builder)
    {
        builder.ToTable("interview");
        builder.HasKey(interview => interview.Id);

        builder.Property(interview => interview.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(interview => interview.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(interview => interview.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(interview => interview.StageId).HasColumnName("stage_id");
        builder.Property(interview => interview.StageName).HasColumnName("stage_name");
        builder.Property(interview => interview.ScheduledAt).HasColumnName("scheduled_at").IsRequired();
        builder.Property(interview => interview.DurationMin).HasColumnName("duration_min").HasDefaultValue((short)45);
        builder.Property(interview => interview.Location).HasColumnName("location");
        builder.Property(interview => interview.CancelReason).HasColumnName("cancel_reason");
        builder.Property(interview => interview.ResultedAt).HasColumnName("resulted_at");
        builder.Property(interview => interview.ResultNote).HasColumnName("result_note");
        builder.Property(interview => interview.ResultedBy).HasColumnName("resulted_by");
        builder.Property(interview => interview.Result)
            .HasColumnName("result")
            .HasConversion(
                result => result == null ? null : result == InterviewResult.Passed ? "passed" : "failed",
                value => value == null ? null : value == "passed" ? InterviewResult.Passed : InterviewResult.Failed);
        builder.Property(interview => interview.CreatedBy).HasColumnName("created_by").IsRequired();

        builder.Property(interview => interview.Mode)
            .HasColumnName("mode")
            .HasConversion(
                mode => InterviewWords.ToDatabase(mode),
                value => InterviewWords.ModeFromDatabase(value));

        builder.Property(interview => interview.Status)
            .HasColumnName("status")
            .HasConversion(
                status => InterviewWords.ToDatabase(status),
                value => InterviewWords.StatusFromDatabase(value))
            .HasDefaultValue(InterviewStatus.Scheduled);

        builder.HasIndex(interview => new { interview.TenantId, interview.ApplicationId, interview.ScheduledAt })
            .HasDatabaseName("interview_application");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("interview_mode_check", "mode in ('in_person','phone','video')");
            table.HasCheckConstraint(
                "interview_status_check", "status in ('scheduled','completed','cancelled','no_show')");
            table.HasCheckConstraint("interview_duration_check", "duration_min between 15 and 480");
            table.HasCheckConstraint("interview_result_check", "result is null or result in ('passed','failed')");
        });

        builder.HasOne<Domain.Pipeline.CandidateApplication>()
            .WithMany()
            .HasForeignKey(interview => interview.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(interview => interview.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<InterviewStage>()
            .WithMany()
            .HasForeignKey(interview => interview.StageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(interview => interview.ResultedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InterviewStageConfiguration : IEntityTypeConfiguration<InterviewStage>
{
    public void Configure(EntityTypeBuilder<InterviewStage> builder)
    {
        builder.ToTable("interview_stage");
        builder.HasKey(stage => stage.Id);

        builder.Property(stage => stage.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(stage => stage.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(stage => stage.TemplateId).HasColumnName("template_id").IsRequired();
        builder.Property(stage => stage.Key).HasColumnName("key").IsRequired();
        builder.Property(stage => stage.Name).HasColumnName("name").IsRequired();
        builder.Property(stage => stage.Position).HasColumnName("position").IsRequired();
        builder.Property(stage => stage.EvaluatorLevel).HasColumnName("evaluator_level").IsRequired().HasDefaultValue((short)1);
        builder.Property(stage => stage.Required).HasColumnName("required").IsRequired().HasDefaultValue(true);
        builder.Property(stage => stage.Active).HasColumnName("active").IsRequired().HasDefaultValue(true);
        builder.Property(stage => stage.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(stage => new { stage.TemplateId, stage.Key }).IsUnique();
        builder.HasIndex(stage => new { stage.TenantId, stage.TemplateId, stage.Position });

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("interview_stage_position_check", "position between 1 and 20");
            table.HasCheckConstraint("interview_stage_evaluator_level_check", "evaluator_level between 1 and 10");
        });

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(stage => stage.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Domain.Catalogs.JobTemplate>()
            .WithMany()
            .HasForeignKey(stage => stage.TemplateId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class InterviewProposalConfiguration : IEntityTypeConfiguration<InterviewProposal>
{
    public void Configure(EntityTypeBuilder<InterviewProposal> builder)
    {
        builder.ToTable("interview_proposal");
        builder.HasKey(proposal => proposal.Id);

        builder.Property(proposal => proposal.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(proposal => proposal.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(proposal => proposal.InterviewId).HasColumnName("interview_id").IsRequired();
        builder.Property(proposal => proposal.ScheduledAt).HasColumnName("scheduled_at").IsRequired();
        builder.Property(proposal => proposal.Status)
            .HasColumnName("status")
            .HasConversion(
                status => InterviewProposalWords.Status(status),
                value => InterviewProposalWords.Status(value))
            .HasDefaultValue(InterviewProposalStatus.Pending);
        builder.Property(proposal => proposal.Reason).HasColumnName("reason");
        builder.Property(proposal => proposal.ProposedBy).HasColumnName("proposed_by").IsRequired();
        builder.Property(proposal => proposal.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(proposal => proposal.RespondedBy).HasColumnName("responded_by");
        builder.Property(proposal => proposal.RespondedAt).HasColumnName("responded_at");

        // One pending proposal per interview; the superseded and answered rows keep the history.
        builder.HasIndex(proposal => proposal.InterviewId)
            .IsUnique()
            .HasFilter("status = 'pending'")
            .HasDatabaseName("interview_proposal_pending");
        builder.HasIndex(proposal => new { proposal.TenantId, proposal.InterviewId, proposal.CreatedAt });

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "interview_proposal_status_check",
                "status in ('pending','accepted','rejected','superseded')");
        });

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(proposal => proposal.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Interview>()
            .WithMany()
            .HasForeignKey(proposal => proposal.InterviewId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(proposal => proposal.ProposedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(proposal => proposal.RespondedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InterviewPanelConfiguration : IEntityTypeConfiguration<InterviewPanel>
{
    public void Configure(EntityTypeBuilder<InterviewPanel> builder)
    {
        builder.ToTable("interview_panel");
        builder.HasKey(panel => new { panel.InterviewId, panel.UserId });

        builder.Property(panel => panel.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(panel => panel.InterviewId).HasColumnName("interview_id");
        builder.Property(panel => panel.UserId).HasColumnName("user_id");

        builder.HasOne<Interview>()
            .WithMany()
            .HasForeignKey(panel => panel.InterviewId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(panel => panel.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InterviewFeedbackConfiguration : IEntityTypeConfiguration<InterviewFeedback>
{
    public void Configure(EntityTypeBuilder<InterviewFeedback> builder)
    {
        builder.ToTable("interview_feedback");
        builder.HasKey(feedback => feedback.Id);

        builder.Property(feedback => feedback.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(feedback => feedback.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(feedback => feedback.InterviewId).HasColumnName("interview_id").IsRequired();
        builder.Property(feedback => feedback.InterviewerId).HasColumnName("interviewer_id").IsRequired();
        builder.Property(feedback => feedback.Version).HasColumnName("version").HasDefaultValue((short)1);
        builder.Property(feedback => feedback.WeightedScore).HasColumnName("weighted_score").HasColumnType("numeric(4,2)");
        builder.Property(feedback => feedback.Comment).HasColumnName("comment");
        builder.Property(feedback => feedback.SubmittedAt).HasColumnName("submitted_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        builder.Property(feedback => feedback.Scores)
            .HasColumnName("scores")
            .HasColumnType("jsonb")
            .HasConversion(JsonColumns.Object, JsonColumns.ObjectComparer)
            .IsRequired();

        builder.Property(feedback => feedback.Recommendation)
            .HasColumnName("recommendation")
            .HasConversion(
                recommendation => InterviewWords.ToDatabase(recommendation),
                value => InterviewWords.RecommendationFromDatabase(value));

        builder.HasIndex(feedback => new { feedback.InterviewId, feedback.InterviewerId, feedback.Version })
            .IsUnique()
            .HasDatabaseName("interview_feedback_version");

        builder.ToTable(table =>
            table.HasCheckConstraint(
                "interview_feedback_recommendation_check",
                "recommendation in ('hire','no_hire','undecided')"));

        builder.HasOne<Interview>()
            .WithMany()
            .HasForeignKey(feedback => feedback.InterviewId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(feedback => feedback.InterviewerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CompetencyConfiguration : IEntityTypeConfiguration<Competency>
{
    public void Configure(EntityTypeBuilder<Competency> builder)
    {
        builder.ToTable("competency");
        builder.HasKey(competency => competency.Id);

        builder.Property(competency => competency.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(competency => competency.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(competency => competency.Key).HasColumnName("key").IsRequired();
        builder.Property(competency => competency.Name).HasColumnName("name").IsRequired();
        builder.Property(competency => competency.Weight).HasColumnName("weight").HasColumnType("numeric(4,3)").IsRequired();
        builder.Property(competency => competency.Position).HasColumnName("position").IsRequired();
        builder.Property(competency => competency.Active).HasColumnName("active").HasDefaultValue(true);

        builder.HasIndex(competency => new { competency.TenantId, competency.Key })
            .IsUnique()
            .HasDatabaseName("competency_key");

        builder.HasIndex(competency => new { competency.TenantId, competency.Position })
            .IsUnique()
            .HasDatabaseName("competency_position");

        builder.ToTable(table =>
            table.HasCheckConstraint("competency_weight_check", "weight > 0 and weight <= 1"));
    }
}

internal sealed class InterviewHistoryConfiguration : IEntityTypeConfiguration<InterviewHistory>
{
    public void Configure(EntityTypeBuilder<InterviewHistory> builder)
    {
        builder.ToTable("interview_history");
        builder.HasKey(history => history.Id);

        builder.Property(history => history.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(history => history.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(history => history.InterviewId).HasColumnName("interview_id").IsRequired();
        builder.Property(history => history.PreviousScheduledAt).HasColumnName("previous_scheduled_at");
        builder.Property(history => history.PreviousDurationMin).HasColumnName("previous_duration_min");
        builder.Property(history => history.PreviousLocation).HasColumnName("previous_location");
        builder.Property(history => history.Reason).HasColumnName("reason");
        builder.Property(history => history.ChangedBy).HasColumnName("changed_by").IsRequired();
        builder.Property(history => history.ChangedAt).HasColumnName("changed_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        builder.Property(history => history.Action)
            .HasColumnName("action")
            .HasConversion(
                change => InterviewWords.ToDatabase(change),
                value => InterviewWords.ChangeFromDatabase(value));

        builder.Property(history => history.PreviousMode)
            .HasColumnName("previous_mode")
            .HasConversion(new ValueConverter<InterviewMode, string>(
                mode => InterviewWords.ToDatabase(mode),
                value => InterviewWords.ModeFromDatabase(value)));

        builder.HasIndex(history => new { history.TenantId, history.InterviewId, history.ChangedAt })
            .HasDatabaseName("interview_history_slot");

        builder.ToTable(table =>
            table.HasCheckConstraint("interview_history_action_check", "action in ('rescheduled','cancelled')"));

        builder.HasOne<Interview>()
            .WithMany()
            .HasForeignKey(history => history.InterviewId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(history => history.ChangedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
