using Cantera.Domain.Candidates;
using Cantera.Domain.Health;
using Cantera.Domain.Iam;
using Cantera.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>V2-029. One published version per tenant; drafts can coexist with it.</summary>
internal sealed class HealthQuestionnaireConfiguration : IEntityTypeConfiguration<HealthQuestionnaire>
{
    public void Configure(EntityTypeBuilder<HealthQuestionnaire> builder)
    {
        builder.ToTable("health_questionnaire");
        builder.HasKey(row => row.Id);

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(row => row.Version).HasColumnName("version").IsRequired();
        builder.Property(row => row.Status)
            .HasColumnName("status")
            .HasConversion(
                status => HealthWords.Questionnaire(status),
                value => HealthWords.Questionnaire(value))
            .IsRequired();
        builder.Property(row => row.PublishedAt).HasColumnName("published_at");
        builder.Property(row => row.PublishedBy).HasColumnName("published_by");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(row => new { row.TenantId, row.Version }).IsUnique();
        builder.HasIndex(row => row.TenantId)
            .IsUnique()
            .HasFilter("status = 'published'")
            .HasDatabaseName("health_questionnaire_published");

        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(row => row.PublishedBy).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class HealthQuestionConfiguration : IEntityTypeConfiguration<HealthQuestion>
{
    public void Configure(EntityTypeBuilder<HealthQuestion> builder)
    {
        builder.ToTable("health_question");
        builder.HasKey(row => row.Id);

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(row => row.QuestionnaireId).HasColumnName("questionnaire_id").IsRequired();
        builder.Property(row => row.Key).HasColumnName("key").IsRequired();
        builder.Property(row => row.Text).HasColumnName("text").IsRequired();
        builder.Property(row => row.HelpText).HasColumnName("help_text");
        builder.Property(row => row.Kind)
            .HasColumnName("kind")
            .HasConversion(
                kind => HealthWords.Question(kind),
                value => HealthWords.Question(value))
            .IsRequired();
        builder.Property(row => row.Position).HasColumnName("position").IsRequired();
        builder.Property(row => row.Required).HasColumnName("required").IsRequired();
        builder.Property(row => row.Active).HasColumnName("active").IsRequired().HasDefaultValue(true);
        builder.Property(row => row.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(row => new { row.QuestionnaireId, row.Key }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.Position });

        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<HealthQuestionnaire>().WithMany().HasForeignKey(row => row.QuestionnaireId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class HealthOptionConfiguration : IEntityTypeConfiguration<HealthOption>
{
    public void Configure(EntityTypeBuilder<HealthOption> builder)
    {
        builder.ToTable("health_option");
        builder.HasKey(row => row.Id);

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(row => row.QuestionId).HasColumnName("question_id").IsRequired();
        builder.Property(row => row.Key).HasColumnName("key").IsRequired();
        builder.Property(row => row.Label).HasColumnName("label").IsRequired();
        builder.Property(row => row.Position).HasColumnName("position").IsRequired();
        builder.Property(row => row.Active).HasColumnName("active").IsRequired().HasDefaultValue(true);

        builder.HasIndex(row => new { row.QuestionId, row.Key }).IsUnique();

        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<HealthQuestion>().WithMany().HasForeignKey(row => row.QuestionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class HealthAnswerConfiguration : IEntityTypeConfiguration<HealthAnswer>
{
    public void Configure(EntityTypeBuilder<HealthAnswer> builder)
    {
        builder.ToTable("health_answer");
        builder.HasKey(row => row.Id);

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(row => row.CandidateId).HasColumnName("candidate_id").IsRequired();
        builder.Property(row => row.QuestionnaireId).HasColumnName("questionnaire_id").IsRequired();
        builder.Property(row => row.QuestionId).HasColumnName("question_id").IsRequired();
        builder.Property(row => row.OptionId).HasColumnName("option_id");
        builder.Property(row => row.TextValue).HasColumnName("text_value");
        builder.Property(row => row.NumberValue).HasColumnName("number_value").HasColumnType("numeric(19,4)");
        builder.Property(row => row.BooleanValue).HasColumnName("boolean_value");
        builder.Property(row => row.SubmittedAt).HasColumnName("submitted_at");
        builder.Property(row => row.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(row => row.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(row => new { row.CandidateId, row.QuestionnaireId, row.QuestionId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.CandidateId, row.SubmittedAt });

        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Candidate>().WithMany().HasForeignKey(row => row.CandidateId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<HealthQuestionnaire>().WithMany().HasForeignKey(row => row.QuestionnaireId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HealthQuestion>().WithMany().HasForeignKey(row => row.QuestionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HealthOption>().WithMany().HasForeignKey(row => row.OptionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class HealthConditionConfiguration : IEntityTypeConfiguration<HealthCondition>
{
    public void Configure(EntityTypeBuilder<HealthCondition> builder)
    {
        builder.ToTable("health_condition");
        builder.HasKey(row => row.Id);

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(row => row.QuestionId).HasColumnName("question_id").IsRequired();
        builder.Property(row => row.ParentQuestionId).HasColumnName("parent_question_id").IsRequired();
        builder.Property(row => row.ParentOptionId).HasColumnName("parent_option_id").IsRequired();
        builder.Property(row => row.Effect)
            .HasColumnName("effect")
            .HasConversion(
                effect => HealthWords.Condition(effect),
                value => HealthWords.Condition(value))
            .IsRequired();
        builder.Property(row => row.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(row => new { row.QuestionId, row.ParentOptionId }).IsUnique();

        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<HealthQuestion>().WithMany().HasForeignKey(row => row.QuestionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<HealthQuestion>().WithMany().HasForeignKey(row => row.ParentQuestionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HealthOption>().WithMany().HasForeignKey(row => row.ParentOptionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class HealthRuleConfiguration : IEntityTypeConfiguration<HealthRule>
{
    public void Configure(EntityTypeBuilder<HealthRule> builder)
    {
        builder.ToTable("health_rule");
        builder.HasKey(row => row.Id);

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(row => row.Key).HasColumnName("key").IsRequired();
        builder.Property(row => row.Name).HasColumnName("name").IsRequired();
        builder.Property(row => row.QuestionId).HasColumnName("question_id").IsRequired();
        builder.Property(row => row.OptionId).HasColumnName("option_id").IsRequired();
        builder.Property(row => row.ProcedureKey).HasColumnName("procedure_key").IsRequired();
        builder.Property(row => row.Priority)
            .HasColumnName("priority")
            .HasConversion(
                priority => HealthWords.Priority(priority),
                value => HealthWords.Priority(value))
            .IsRequired();
        builder.Property(row => row.AlertText).HasColumnName("alert_text");
        builder.Property(row => row.Active).HasColumnName("active").IsRequired().HasDefaultValue(true);
        builder.Property(row => row.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(row => new { row.TenantId, row.Key }).IsUnique();

        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<HealthQuestion>().WithMany().HasForeignKey(row => row.QuestionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<HealthOption>().WithMany().HasForeignKey(row => row.OptionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class HealthProcedureConfiguration : IEntityTypeConfiguration<HealthProcedure>
{
    public void Configure(EntityTypeBuilder<HealthProcedure> builder)
    {
        builder.ToTable("health_procedure");
        builder.HasKey(row => row.Id);

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(row => row.CandidateId).HasColumnName("candidate_id").IsRequired();
        builder.Property(row => row.RuleId).HasColumnName("rule_id").IsRequired();
        builder.Property(row => row.Status)
            .HasColumnName("status")
            .HasConversion(
                status => HealthWords.Procedure(status),
                value => HealthWords.Procedure(value))
            .IsRequired();
        builder.Property(row => row.Priority)
            .HasColumnName("priority")
            .HasConversion(
                priority => HealthWords.Priority(priority),
                value => HealthWords.Priority(value))
            .IsRequired();
        builder.Property(row => row.Notes).HasColumnName("notes");
        builder.Property(row => row.AssignedTo).HasColumnName("assigned_to");
        builder.Property(row => row.OpenedAt).HasColumnName("opened_at").IsRequired();
        builder.Property(row => row.AttendedAt).HasColumnName("attended_at");
        builder.Property(row => row.AttendedBy).HasColumnName("attended_by");

        builder.HasIndex(row => new { row.CandidateId, row.RuleId })
            .IsUnique()
            .HasFilter("status = 'open'")
            .HasDatabaseName("health_procedure_open");
        builder.HasIndex(row => new { row.TenantId, row.Status, row.Priority });

        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Candidate>().WithMany().HasForeignKey(row => row.CandidateId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<HealthRule>().WithMany().HasForeignKey(row => row.RuleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(row => row.AssignedTo).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(row => row.AttendedBy).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class HealthProcedureLogConfiguration : IEntityTypeConfiguration<HealthProcedureLog>
{
    public void Configure(EntityTypeBuilder<HealthProcedureLog> builder)
    {
        builder.ToTable("health_procedure_log");
        builder.HasKey(row => row.Id);

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(row => row.ProcedureId).HasColumnName("procedure_id").IsRequired();
        builder.Property(row => row.ActorId).HasColumnName("actor_id");
        builder.Property(row => row.Action).HasColumnName("action").IsRequired();
        builder.Property(row => row.Note).HasColumnName("note");
        builder.Property(row => row.OccurredAt).HasColumnName("occurred_at").IsRequired();

        builder.HasIndex(row => new { row.ProcedureId, row.OccurredAt });

        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<HealthProcedure>().WithMany().HasForeignKey(row => row.ProcedureId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class HealthAccessLogConfiguration : IEntityTypeConfiguration<HealthAccessLog>
{
    public void Configure(EntityTypeBuilder<HealthAccessLog> builder)
    {
        builder.ToTable("health_access_log");
        builder.HasKey(row => row.Id);

        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(row => row.CandidateId).HasColumnName("candidate_id").IsRequired();
        builder.Property(row => row.ActorId).HasColumnName("actor_id");
        builder.Property(row => row.Purpose).HasColumnName("purpose").IsRequired();
        builder.Property(row => row.OccurredAt).HasColumnName("occurred_at").IsRequired();

        builder.HasIndex(row => new { row.TenantId, row.CandidateId, row.OccurredAt });

        builder.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Candidate>().WithMany().HasForeignKey(row => row.CandidateId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
