using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Application.Health;
using Cantera.Domain.Candidates;
using Cantera.Domain.Common;
using Cantera.Domain.Interviews;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// V2-061. The validation checklist of one finalist: identity, documents, screening, interview
/// results, salary band, references, health questionnaire, start date and contract type. Each point
/// answers ready or blocked with the reason, and validation asks this same calculation.
/// </summary>
public sealed class EfFinalistChecklistDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    ICandidateDocumentDirectory documents,
    IHealthRecordDirectory health) : IFinalistChecklistDirectory
{
    public async Task<FinalistChecklistView> GetAsync(
        Guid applicationId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var profile = await db.CandidateProfiles.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.CandidateId == application.CandidateId, cancellationToken);

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == application.VacancyId, cancellationToken);

        var template = vacancy is null
            ? null
            : await db.JobTemplates.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == vacancy.TemplateId, cancellationToken);

        var request = vacancy is null
            ? null
            : await db.HeadcountRequests.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == vacancy.RequestId, cancellationToken);

        var interviews = await db.Interviews.AsNoTracking()
            .Where(interview => interview.ApplicationId == applicationId)
            .Select(interview => interview.Result)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var checklist = await documents.ChecklistForApplicationAsync(applicationId, cancellationToken);
        var record = await health.GetAsync(application.CandidateId, cancellationToken);

        var items = new List<FinalistCheckItem>
        {
            Item(
                "identity",
                "Identidad y datos personales",
                profile is not null
                    && !string.IsNullOrWhiteSpace(profile.CurpHash)
                    && profile.BirthDate != default
                    && !string.IsNullOrWhiteSpace(profile.Street),
                profile is null ? "El candidato no ha capturado su expediente." : null),
            Item(
                "documents",
                "Documentos obligatorios",
                checklist.Complete,
                $"{checklist.Approved} de {checklist.Required} obligatorios aprobados."),
            Item(
                "screening",
                "Filtro",
                application.ScreeningResult == ScreeningResult.Passed,
                application.ScreeningResult is null
                    ? "La postulación no tiene filtro."
                    : application.ScreeningResult == ScreeningResult.Passed ? null : "El filtro no fue aprobado."),
            Item(
                "interviews",
                "Retroalimentación de entrevistas",
                interviews.Count > 0 && interviews.All(result => result == InterviewResult.Passed),
                interviews.Count == 0
                    ? "La postulación no tiene entrevistas."
                    : $"{interviews.Count(result => result == InterviewResult.Passed)} de {interviews.Count} etapas aprobadas."),
            Item(
                "salary",
                "Banda salarial",
                template is not null && template.SalaryMin > 0 && template.SalaryMax >= template.SalaryMin,
                template is null ? "La vacante no tiene plantilla." : null),
            Item("references", "Referencias", true, "No se capturan referencias en esta versión."),
            Item(
                "health",
                "Cuestionario de salud",
                record.Submitted && record.Complete,
                record.QuestionnaireId is null
                    ? "No hay cuestionario de salud publicado."
                    : record.Complete ? null : "El cuestionario de salud está incompleto."),
            Item(
                "startDate",
                "Fecha de inicio",
                request?.TargetStartDate is not null,
                request?.TargetStartDate is null ? "La solicitud no tiene fecha de inicio." : null),
            Item("contractType", "Tipo de contrato", true, "Se define al contratar."),
        };

        return new FinalistChecklistView(applicationId, items.All(item => item.Ready), items);
    }

    private static FinalistCheckItem Item(string key, string name, bool ready, string? detail) =>
        new(key, name, ready, ready ? detail : detail ?? "Pendiente.");

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("The finalist checklist is read inside a tenant; none is bound.");
}
