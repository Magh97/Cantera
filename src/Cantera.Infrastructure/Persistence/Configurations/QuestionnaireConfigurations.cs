using System.Text.Json;
using System.Text.Json.Nodes;
using Cantera.Domain.Questionnaires;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Cantera.Infrastructure.Persistence.Configurations;

/// <summary>The schema's words for the questionnaire, resolved through methods for the expression trees.</summary>
internal static class QuestionnaireWords
{
    public static string ToDatabase(QuestionnaireScope scope) =>
        scope == QuestionnaireScope.General ? "general" : "job";

    public static QuestionnaireScope ScopeFromDatabase(string value) =>
        value == "general" ? QuestionnaireScope.General : QuestionnaireScope.Job;

    public static string ToDatabase(QuestionKind kind) => kind switch
    {
        QuestionKind.YesNo => "yes_no",
        QuestionKind.SingleChoice => "single_choice",
        QuestionKind.MultiChoice => "multi_choice",
        QuestionKind.Number => "number",
        QuestionKind.Date => "date",
        _ => "text",
    };

    public static QuestionKind KindFromDatabase(string value) => value switch
    {
        "yes_no" => QuestionKind.YesNo,
        "single_choice" => QuestionKind.SingleChoice,
        "multi_choice" => QuestionKind.MultiChoice,
        "number" => QuestionKind.Number,
        "date" => QuestionKind.Date,
        _ => QuestionKind.Text,
    };

    public static string ToDatabase(ConditionOperator op) => op switch
    {
        ConditionOperator.Equals => "equals",
        ConditionOperator.NotEquals => "not_equals",
        ConditionOperator.In => "in",
        ConditionOperator.IsTrue => "is_true",
        ConditionOperator.IsFalse => "is_false",
        ConditionOperator.GreaterThan => "greater_than",
        _ => "less_than",
    };

    public static ConditionOperator OperatorFromDatabase(string value) => value switch
    {
        "equals" => ConditionOperator.Equals,
        "not_equals" => ConditionOperator.NotEquals,
        "in" => ConditionOperator.In,
        "is_true" => ConditionOperator.IsTrue,
        "is_false" => ConditionOperator.IsFalse,
        "greater_than" => ConditionOperator.GreaterThan,
        _ => ConditionOperator.LessThan,
    };
}

/// <summary>JSON columns: the database reads jsonb, the domain reads nodes.</summary>
internal static class JsonColumns
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static readonly ValueConverter<JsonNode?, string?> Node = new(
        node => node == null ? null : node.ToJsonString(Json),
        text => text == null ? null : JsonNode.Parse(text));

    public static readonly ValueComparer<JsonNode?> NodeComparer = new(
        (left, right) => Serialize(left) == Serialize(right),
        node => Hash(node),
        node => Clone(node));

    public static readonly ValueConverter<JsonArray, string> Array = new(
        array => array.ToJsonString(Json),
        text => JsonNode.Parse(text) as JsonArray ?? new JsonArray());

    public static readonly ValueComparer<JsonArray> ArrayComparer = new(
        (left, right) => left!.ToJsonString(Json) == right!.ToJsonString(Json),
        array => array.ToJsonString(Json).GetHashCode(),
        array => JsonNode.Parse(array.ToJsonString(Json)) as JsonArray ?? new JsonArray());

    public static readonly ValueConverter<JsonObject, string> Object = new(
        value => value.ToJsonString(Json),
        text => JsonNode.Parse(text) as JsonObject ?? new JsonObject());

    public static readonly ValueComparer<JsonObject> ObjectComparer = new(
        (left, right) => left!.ToJsonString(Json) == right!.ToJsonString(Json),
        value => value.ToJsonString(Json).GetHashCode(),
        value => JsonNode.Parse(value.ToJsonString(Json)) as JsonObject ?? new JsonObject());

    private static string? Serialize(JsonNode? node) => node?.ToJsonString(Json);

    private static int Hash(JsonNode? node) => Serialize(node)?.GetHashCode() ?? 0;

    private static JsonNode? Clone(JsonNode? node) => node is null ? null : JsonNode.Parse(node.ToJsonString(Json));
}

internal sealed class QuestionnaireConfiguration : IEntityTypeConfiguration<Questionnaire>
{
    public void Configure(EntityTypeBuilder<Questionnaire> builder)
    {
        builder.ToTable("questionnaire");
        builder.HasKey(questionnaire => questionnaire.Id);

        builder.Property(questionnaire => questionnaire.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(questionnaire => questionnaire.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(questionnaire => questionnaire.JobTemplateId).HasColumnName("job_template_id");
        builder.Property(questionnaire => questionnaire.Name).HasColumnName("name").IsRequired();
        builder.Property(questionnaire => questionnaire.Version).HasColumnName("version").HasDefaultValue(1);
        builder.Property(questionnaire => questionnaire.Active).HasColumnName("active").HasDefaultValue(true);
        builder.Property(questionnaire => questionnaire.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        builder.Property(questionnaire => questionnaire.Scope)
            .HasColumnName("scope")
            .HasConversion(
                scope => QuestionnaireWords.ToDatabase(scope),
                value => QuestionnaireWords.ScopeFromDatabase(value));

        // SCR-01. Exactly one general version is active per tenant; SCR-04 says the same per template.
        builder.HasIndex(questionnaire => questionnaire.TenantId)
            .IsUnique()
            .HasFilter("scope = 'general' and active")
            .HasDatabaseName("questionnaire_active_general");

        builder.HasIndex(questionnaire => new { questionnaire.TenantId, questionnaire.JobTemplateId })
            .IsUnique()
            .HasFilter("scope = 'job' and active")
            .HasDatabaseName("questionnaire_active_job");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("questionnaire_scope_check", "scope in ('general','job')");
            table.HasCheckConstraint(
                "questionnaire_job_template_check",
                "(scope = 'job') = (job_template_id is not null)");
        });

        builder.HasOne<Domain.Catalogs.JobTemplate>()
            .WithMany()
            .HasForeignKey(questionnaire => questionnaire.JobTemplateId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class QuestionnaireQuestionConfiguration : IEntityTypeConfiguration<QuestionnaireQuestion>
{
    public void Configure(EntityTypeBuilder<QuestionnaireQuestion> builder)
    {
        builder.ToTable("questionnaire_question");
        builder.HasKey(question => question.Id);

        builder.Property(question => question.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(question => question.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(question => question.QuestionnaireId).HasColumnName("questionnaire_id").IsRequired();
        builder.Property(question => question.Code).HasColumnName("code").IsRequired();
        builder.Property(question => question.OrderNo).HasColumnName("order_no").IsRequired();
        builder.Property(question => question.Prompt).HasColumnName("prompt").IsRequired();
        builder.Property(question => question.Help).HasColumnName("help");
        builder.Property(question => question.Required).HasColumnName("required").HasDefaultValue(true);
        builder.Property(question => question.Knockout).HasColumnName("knockout").HasDefaultValue(false);
        builder.Property(question => question.RedFlag).HasColumnName("red_flag").HasDefaultValue(false);

        builder.Property(question => question.Kind)
            .HasColumnName("kind")
            .HasConversion(
                kind => QuestionnaireWords.ToDatabase(kind),
                value => QuestionnaireWords.KindFromDatabase(value));

        builder.Property(question => question.Options)
            .HasColumnName("options")
            .HasColumnType("jsonb")
            .HasConversion(JsonColumns.Array, JsonColumns.ArrayComparer)
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        builder.Property(question => question.ExpectedValue)
            .HasColumnName("expected_value")
            .HasColumnType("jsonb")
            .HasConversion(JsonColumns.Node, JsonColumns.NodeComparer);

        builder.HasIndex(question => new { question.QuestionnaireId, question.Code })
            .IsUnique()
            .HasDatabaseName("questionnaire_question_code");

        builder.HasIndex(question => new { question.QuestionnaireId, question.OrderNo })
            .IsUnique()
            .HasDatabaseName("questionnaire_question_order");

        builder.ToTable(table =>
            table.HasCheckConstraint(
                "questionnaire_question_kind_check",
                "kind in ('yes_no','single_choice','multi_choice','number','date','text')"));

        builder.HasOne<Questionnaire>()
            .WithMany()
            .HasForeignKey(question => question.QuestionnaireId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class QuestionnaireConditionConfiguration : IEntityTypeConfiguration<QuestionnaireCondition>
{
    public void Configure(EntityTypeBuilder<QuestionnaireCondition> builder)
    {
        builder.ToTable("questionnaire_condition");
        builder.HasKey(condition => condition.Id);

        builder.Property(condition => condition.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(condition => condition.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(condition => condition.QuestionId).HasColumnName("question_id").IsRequired();
        builder.Property(condition => condition.DependsOnQuestionId).HasColumnName("depends_on_question_id").IsRequired();

        builder.Property(condition => condition.Operator)
            .HasColumnName("operator")
            .HasConversion(
                op => QuestionnaireWords.ToDatabase(op),
                value => QuestionnaireWords.OperatorFromDatabase(value));

        builder.Property(condition => condition.Value)
            .HasColumnName("value")
            .HasColumnType("jsonb")
            .HasConversion(JsonColumns.Node, JsonColumns.NodeComparer);

        // SCR-03. One condition per question, and never on itself.
        builder.HasIndex(condition => condition.QuestionId)
            .IsUnique()
            .HasDatabaseName("questionnaire_condition_question");

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "questionnaire_condition_operator_check",
                "operator in ('equals','not_equals','in','is_true','is_false','greater_than','less_than')");
            table.HasCheckConstraint(
                "questionnaire_condition_self_check",
                "question_id <> depends_on_question_id");
        });

        builder.HasOne<QuestionnaireQuestion>()
            .WithMany()
            .HasForeignKey(condition => condition.QuestionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<QuestionnaireQuestion>()
            .WithMany()
            .HasForeignKey(condition => condition.DependsOnQuestionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VacancyQuestionnaireConfiguration : IEntityTypeConfiguration<VacancyQuestionnaire>
{
    public void Configure(EntityTypeBuilder<VacancyQuestionnaire> builder)
    {
        builder.ToTable("vacancy_questionnaire");
        builder.HasKey(link => new { link.VacancyId, link.QuestionnaireId });

        builder.Property(link => link.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(link => link.VacancyId).HasColumnName("vacancy_id");
        builder.Property(link => link.QuestionnaireId).HasColumnName("questionnaire_id");
        builder.Property(link => link.QuestionnaireVersion).HasColumnName("questionnaire_version").IsRequired();

        builder.HasOne<Domain.Vacancies.Vacancy>()
            .WithMany()
            .HasForeignKey(link => link.VacancyId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Questionnaire>()
            .WithMany()
            .HasForeignKey(link => link.QuestionnaireId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ScreeningDecisionConfiguration : IEntityTypeConfiguration<ScreeningDecision>
{
    public void Configure(EntityTypeBuilder<ScreeningDecision> builder)
    {
        builder.ToTable("screening_decision");
        builder.HasKey(decision => decision.Id);

        builder.Property(decision => decision.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(decision => decision.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(decision => decision.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(decision => decision.Summary).HasColumnName("summary");
        builder.Property(decision => decision.ReasonCode).HasColumnName("reason_code");
        builder.Property(decision => decision.DecidedBy).HasColumnName("decided_by").IsRequired();
        builder.Property(decision => decision.DecidedAt).HasColumnName("decided_at").HasDefaultValueSql("now()").ValueGeneratedOnAdd();

        builder.Property(decision => decision.Result)
            .HasColumnName("result")
            .HasConversion(
                result => PipelineWords.ScreeningToDatabase(result),
                value => PipelineWords.ScreeningFromDatabase(value));

        builder.Property(decision => decision.Answers)
            .HasColumnName("answers")
            .HasColumnType("jsonb")
            .HasConversion(JsonColumns.Array, JsonColumns.ArrayComparer)
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        // The latest decision of an application, which is what the pipeline card and the profile read.
        builder.HasIndex(decision => new { decision.TenantId, decision.ApplicationId, decision.DecidedAt })
            .HasDatabaseName("screening_decision_latest");

        builder.ToTable(table =>
            table.HasCheckConstraint(
                "screening_decision_result_check",
                "result in ('passed','failed','unknown')"));

        builder.HasOne<Domain.Pipeline.CandidateApplication>()
            .WithMany()
            .HasForeignKey(decision => decision.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Domain.Iam.UserAccount>()
            .WithMany()
            .HasForeignKey(decision => decision.DecidedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
