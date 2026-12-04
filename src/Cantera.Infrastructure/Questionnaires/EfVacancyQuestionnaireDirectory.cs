using System.Text.Json.Nodes;
using Cantera.Application.Abstractions;
using Cantera.Application.Questionnaires;
using Cantera.Domain.Common;
using Cantera.Domain.Questionnaires;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Questionnaires;

/// <summary>
/// T-065, SCR-04 and SCR-05. A vacancy with an explicit link answers that version; without one it
/// answers the template's active job questionnaire and the tenant's active general one. Attaching
/// replaces the links and freezes the versions, so a later edit writes version n+1 and does not move
/// what the vacancy already asks.
/// </summary>
public sealed class EfVacancyQuestionnaireDirectory(CanteraDbContext db, ICurrentTenant currentTenant)
    : IVacancyQuestionnaireDirectory
{
    public async Task<VacancyQuestionnaireView> ReadAsync(Guid vacancyId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == vacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var view = await BuildAsync(vacancy, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    public async Task<VacancyQuestionnaireView> AttachAsync(
        Guid vacancyId, Guid? generalQuestionnaireId, Guid? jobQuestionnaireId, CancellationToken cancellationToken)
    {
        var tenantId = TenantId();
        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == vacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        Questionnaire? general = null;
        Questionnaire? job = null;

        if (generalQuestionnaireId is { } generalId)
        {
            general = await db.Questionnaires.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == generalId, cancellationToken)
                ?? throw new DomainException(
                    ErrorCodes.NotFound, "The general questionnaire does not exist.", field: "generalQuestionnaireId");

            if (general.Scope != QuestionnaireScope.General)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "The questionnaire is not a general one.",
                    field: "generalQuestionnaireId");
            }
        }

        if (jobQuestionnaireId is { } jobId)
        {
            job = await db.Questionnaires.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == jobId, cancellationToken)
                ?? throw new DomainException(
                    ErrorCodes.NotFound, "The job questionnaire does not exist.", field: "jobQuestionnaireId");

            if (job.Scope != QuestionnaireScope.Job)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "The questionnaire is not a job one.",
                    field: "jobQuestionnaireId");
            }

            if (job.JobTemplateId != vacancy.TemplateId)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    "The job questionnaire belongs to another template.",
                    field: "jobQuestionnaireId");
            }
        }

        await db.VacancyQuestionnaires
            .Where(link => link.VacancyId == vacancyId)
            .ExecuteDeleteAsync(cancellationToken);

        if (general is not null)
        {
            db.VacancyQuestionnaires.Add(new VacancyQuestionnaire
            {
                TenantId = tenantId,
                VacancyId = vacancyId,
                QuestionnaireId = general.Id,
                QuestionnaireVersion = general.Version,
            });
        }

        if (job is not null)
        {
            db.VacancyQuestionnaires.Add(new VacancyQuestionnaire
            {
                TenantId = tenantId,
                VacancyId = vacancyId,
                QuestionnaireId = job.Id,
                QuestionnaireVersion = job.Version,
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        var view = await BuildAsync(vacancy, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    private async Task<VacancyQuestionnaireView> BuildAsync(Vacancy vacancy, CancellationToken cancellationToken)
    {
        var links = await db.VacancyQuestionnaires.AsNoTracking()
            .Where(link => link.VacancyId == vacancy.Id)
            .ToListAsync(cancellationToken);

        var linkedIds = links.Select(link => link.QuestionnaireId).ToList();
        var linked = await db.Questionnaires.AsNoTracking()
            .Where(questionnaire => linkedIds.Contains(questionnaire.Id))
            .ToListAsync(cancellationToken);

        var general = linked.FirstOrDefault(questionnaire => questionnaire.Scope == QuestionnaireScope.General);
        var job = linked.FirstOrDefault(questionnaire => questionnaire.Scope == QuestionnaireScope.Job);

        var generalInherited = general is null;
        var jobInherited = job is null;

        general ??= await db.Questionnaires.AsNoTracking()
            .FirstOrDefaultAsync(questionnaire => questionnaire.Scope == QuestionnaireScope.General && questionnaire.Active, cancellationToken);

        job ??= await db.Questionnaires.AsNoTracking()
            .FirstOrDefaultAsync(
                questionnaire => questionnaire.Scope == QuestionnaireScope.Job
                    && questionnaire.JobTemplateId == vacancy.TemplateId
                    && questionnaire.Active,
                cancellationToken);

        var questionnaireIds = new[] { general?.Id, job?.Id }
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var questions = await db.QuestionnaireQuestions.AsNoTracking()
            .Where(question => questionnaireIds.Contains(question.QuestionnaireId))
            .OrderBy(question => question.OrderNo)
            .ToListAsync(cancellationToken);

        var questionIds = questions.Select(question => question.Id).ToList();
        var conditions = await db.QuestionnaireConditions.AsNoTracking()
            .Where(condition => questionIds.Contains(condition.QuestionId))
            .ToListAsync(cancellationToken);

        QuestionnaireView? Build(Questionnaire? questionnaire)
        {
            if (questionnaire is null)
            {
                return null;
            }

            var own = questions.Where(question => question.QuestionnaireId == questionnaire.Id).ToList();
            var ownIds = own.Select(question => question.Id).ToHashSet();
            var ownConditions = conditions.Where(condition => ownIds.Contains(condition.QuestionId)).ToList();

            return EfQuestionnaireDirectory.View(questionnaire, own, ownConditions);
        }

        var generalView = Build(general);
        var jobView = Build(job);

        var resolved = QuestionnaireResolver.Resolve(
            generalView, jobView, new Dictionary<string, JsonNode?>());

        return new VacancyQuestionnaireView(
            vacancy.Id,
            general is null ? null : new QuestionnaireLinkView(general.Id, general.Version, general.Name, generalInherited),
            job is null ? null : new QuestionnaireLinkView(job.Id, job.Version, job.Name, jobInherited),
            resolved.Questions);
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A vacancy questionnaire lives inside a tenant; none is bound.");
}
