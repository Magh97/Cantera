using Cantera.Domain.Health;

namespace Cantera.Application.Health;

/// <summary>
/// V2-031. The three questions and rules every tenant starts with. It is data: RH edits the copy,
/// retires it or publishes the next version, and the rule keys stay the same for the first one.
/// </summary>
public sealed record HealthSeed(
    HealthQuestionnaire Questionnaire,
    IReadOnlyList<HealthQuestion> Questions,
    IReadOnlyList<HealthOption> Options,
    IReadOnlyList<HealthRule> Rules);

public static class HealthCatalog
{
    public static HealthSeed Default(Guid tenantId, DateTimeOffset now)
    {
        var questionnaire = new HealthQuestionnaire
        {
            TenantId = tenantId,
            Version = 1,
            Status = HealthQuestionnaireStatus.Published,
            PublishedAt = now,
            CreatedAt = now,
        };

        var allergy = Question(tenantId, questionnaire.Id, "allergy", "¿Tienes alguna alergia?", 1, now);
        var infonavit = Question(tenantId, questionnaire.Id, "infonavit", "¿Estás dado de alta en Infonavit?", 2, now);
        var fonacot = Question(tenantId, questionnaire.Id, "fonacot", "¿Tienes crédito Fonacot?", 3, now);

        var options = new List<HealthOption>
        {
            Option(tenantId, allergy.Id, "yes", "Sí", 1),
            Option(tenantId, allergy.Id, "no", "No", 2),
            Option(tenantId, infonavit.Id, "yes", "Sí", 1),
            Option(tenantId, infonavit.Id, "no", "No", 2),
            Option(tenantId, fonacot.Id, "yes", "Sí", 1),
            Option(tenantId, fonacot.Id, "no", "No", 2),
        };

        var rules = new List<HealthRule>
        {
            Rule(tenantId, "allergy", "Alergia declarada", allergy.Id, options[0].Id,
                "medical_review", HealthProcedurePriority.High,
                "Revisar la alergia antes de la propuesta.", now),
            Rule(tenantId, "infonavit", "Acreditación Infonavit", infonavit.Id, options[2].Id,
                "infonavit_review", HealthProcedurePriority.Medium,
                "Confirmar la acreditación de Infonavit.", now),
            Rule(tenantId, "fonacot", "Crédito Fonacot", fonacot.Id, options[4].Id,
                "fonacot_review", HealthProcedurePriority.Low,
                "Registrar el crédito Fonacot declarado.", now),
        };

        return new HealthSeed(questionnaire, [allergy, infonavit, fonacot], options, rules);
    }

    private static HealthQuestion Question(
        Guid tenantId, Guid questionnaireId, string key, string text, short position, DateTimeOffset now) =>
        new()
        {
            TenantId = tenantId,
            QuestionnaireId = questionnaireId,
            Key = key,
            Text = text,
            Kind = HealthQuestionKind.SingleChoice,
            Position = position,
            Required = true,
            Active = true,
            CreatedAt = now,
        };

    private static HealthOption Option(
        Guid tenantId, Guid questionId, string key, string label, short position) =>
        new()
        {
            TenantId = tenantId,
            QuestionId = questionId,
            Key = key,
            Label = label,
            Position = position,
            Active = true,
        };

    private static HealthRule Rule(
        Guid tenantId,
        string key,
        string name,
        Guid questionId,
        Guid optionId,
        string procedureKey,
        HealthProcedurePriority priority,
        string alertText,
        DateTimeOffset now) =>
        new()
        {
            TenantId = tenantId,
            Key = key,
            Name = name,
            QuestionId = questionId,
            OptionId = optionId,
            ProcedureKey = procedureKey,
            Priority = priority,
            AlertText = alertText,
            Active = true,
            CreatedAt = now,
        };
}
