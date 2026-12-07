using System.Globalization;
using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Domain.Notifications;
using Cantera.Domain.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Cantera.Infrastructure.Notifications;

/// <summary>
/// T-106 and NOT-02. The row carries a key and a subject reference; this resolver turns them into
/// the values the template names. A value the subject cannot provide is left out on purpose: the
/// renderer keeps its token visible instead of sending a sentence with a hole in it.
/// </summary>
public sealed class EfNotificationValues(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IConfiguration configuration) : INotificationValues
{
    public async Task<IReadOnlyDictionary<string, string>> ResolveAsync(
        NotificationLog row, CancellationToken cancellationToken)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        var tenant = await db.Tenants.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == TenantId(), cancellationToken);

        if (tenant is not null)
        {
            values["empresa"] = tenant.LegalName;
        }

        if (row.SubjectRef is not { } id)
        {
            return values;
        }

        if (row.TemplateKey.StartsWith("request.", StringComparison.Ordinal)
            || row.TemplateKey.StartsWith("termination.", StringComparison.Ordinal))
        {
            await ResolveRequestAsync(id, values, cancellationToken);
        }
        else if (row.TemplateKey is NotificationKeys.InterviewProposalProposed
            or NotificationKeys.InterviewProposalAccepted
            or NotificationKeys.InterviewProposalRejected)
        {
            await ResolveInterviewProposalAsync(id, values, cancellationToken);
        }
        else if (row.TemplateKey.StartsWith("interview.", StringComparison.Ordinal))
        {
            await ResolveInterviewAsync(id, values, cancellationToken);
        }
        else if (row.TemplateKey.StartsWith("intake.", StringComparison.Ordinal))
        {
            await ResolveIntakeAsync(id, values, cancellationToken);
        }
        else if (row.TemplateKey.StartsWith("application.", StringComparison.Ordinal))
        {
            await ResolveApplicationAsync(id, values, cancellationToken);
        }
        else if (row.TemplateKey.StartsWith("client.submission.", StringComparison.Ordinal)
            || row.TemplateKey.StartsWith("placement.", StringComparison.Ordinal))
        {
            await FillApplicationAsync(id, values, cancellationToken);

            var submission = await db.ClientSubmissions.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.ApplicationId == id, cancellationToken);

            if (submission?.Reason is { } reason)
            {
                values["motivo"] = reason;
            }
        }
        else if (row.TemplateKey.StartsWith("signing.", StringComparison.Ordinal))
        {
            await ResolveSigningAsync(id, values, cancellationToken);
        }
        else if (row.TemplateKey == NotificationKeys.ContractEnded)
        {
            await ResolveContractEndedAsync(id, values, cancellationToken);
        }
        else if (row.TemplateKey.StartsWith("employee.", StringComparison.Ordinal))
        {
            await ResolveEmployeeAsync(id, values, cancellationToken);
        }
        else if (row.TemplateKey.StartsWith("offer.", StringComparison.Ordinal))
        {
            await ResolveOfferAsync(id, values, cancellationToken);
        }
        else if (row.TemplateKey.StartsWith("contract.", StringComparison.Ordinal))
        {
            await ResolveContractAsync(id, values, cancellationToken);
        }
        else if (row.TemplateKey.StartsWith("candidate.", StringComparison.Ordinal))
        {
            await ResolveCandidateDocumentAsync(id, row.TemplateKey, values, cancellationToken);
        }
        else if (row.TemplateKey.StartsWith("finalist.", StringComparison.Ordinal))
        {
            await FillApplicationAsync(id, values, cancellationToken);
        }

        return values;
    }

    private async Task ResolveRequestAsync(
        Guid id, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        var request = await db.HeadcountRequests.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (request is null)
        {
            return;
        }

        values["folio"] = Folio(request.Id);

        var position = await db.Positions.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == request.PositionId, cancellationToken);
        var template = await db.JobTemplates.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == request.TemplateId, cancellationToken);

        values["puesto"] = position?.Title ?? template?.Name ?? string.Empty;

        var reason = await db.RequestApprovals.AsNoTracking()
            .Where(approval => approval.RequestId == id && approval.Decision == ApprovalDecision.Rejected)
            .OrderByDescending(approval => approval.Level)
            .ThenByDescending(approval => approval.DecidedAt)
            .Select(approval => approval.Reason)
            .FirstOrDefaultAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(reason))
        {
            values["motivo"] = reason;
        }
    }

    private async Task ResolveInterviewAsync(
        Guid id, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        var interview = await db.Interviews.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (interview is null)
        {
            return;
        }

        values["fecha"] = interview.ScheduledAt.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        if (!string.IsNullOrWhiteSpace(interview.CancelReason))
        {
            values["motivo"] = interview.CancelReason;
        }

        await FillApplicationAsync(interview.ApplicationId, values, cancellationToken);
    }

    /// <summary>
    /// V2-067. A proposal notice names the offered instant, not the interview's current one, and
    /// keeps the rejection reason when there is one.
    /// </summary>
    private async Task ResolveInterviewProposalAsync(
        Guid id, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        var proposal = await db.InterviewProposals.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (proposal is null)
        {
            return;
        }

        values["fecha"] = proposal.ScheduledAt.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        if (!string.IsNullOrWhiteSpace(proposal.Reason))
        {
            values["motivo"] = proposal.Reason;
        }

        var interview = await db.Interviews.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == proposal.InterviewId, cancellationToken);

        if (interview is not null)
        {
            await FillApplicationAsync(interview.ApplicationId, values, cancellationToken);
        }
    }

    /// <summary>V2-081. A signing notice names the offered instant and, when cancelled, its reason.</summary>
    private async Task ResolveSigningAsync(
        Guid id, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        var appointment = await db.SigningAppointments.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (appointment is null)
        {
            return;
        }

        values["fecha"] = appointment.ScheduledAt.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        var reason = appointment.CancelReason ?? appointment.ChangeReason;

        if (!string.IsNullOrWhiteSpace(reason))
        {
            values["motivo"] = reason;
        }

        await FillApplicationAsync(appointment.ApplicationId, values, cancellationToken);
    }

    private async Task ResolveContractEndedAsync(
        Guid id, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        var contract = await db.Contracts.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (contract is null)
        {
            return;
        }

        await FillApplicationAsync(contract.ApplicationId, values, cancellationToken);

        if (contract.EndDate is { } end)
        {
            values["fecha"] = end.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }
    }

    private async Task ResolveEmployeeAsync(
        Guid id, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        var employee = await db.Employees.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (employee is null)
        {
            return;
        }

        values["candidato"] = employee.FullName;

        var date = employee.TerminationDate ?? employee.ScheduledTerminationDate;

        if (date is { } day)
        {
            values["fecha"] = day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }

        if (!string.IsNullOrWhiteSpace(employee.TerminationReason ?? employee.ScheduledTerminationReason))
        {
            values["motivo"] = employee.TerminationReason ?? employee.ScheduledTerminationReason!;
        }
    }

    private async Task ResolveIntakeAsync(
        Guid id, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        var intake = await db.Intakes.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (intake is null)
        {
            return;
        }

        values["candidato"] = intake.FromAddress;

        if (intake.VacancyId is { } vacancyId)
        {
            var vacancy = await db.Vacancies.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == vacancyId, cancellationToken);

            if (vacancy is not null)
            {
                values["puesto"] = vacancy.TemplateSnapshot.PositionTitle;
            }
        }
    }

    private async Task ResolveApplicationAsync(
        Guid id, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        await FillApplicationAsync(id, values, cancellationToken);

        var reason = await db.StageTransitions.AsNoTracking()
            .Where(transition => transition.ApplicationId == id && transition.ReasonCode != null)
            .OrderByDescending(transition => transition.OccurredAt)
            .Select(transition => transition.ReasonCode)
            .FirstOrDefaultAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(reason))
        {
            values["motivo"] = reason;
        }
    }

    private async Task ResolveOfferAsync(
        Guid id, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        var offer = await db.Offers.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (offer is null)
        {
            return;
        }

        await FillApplicationAsync(offer.ApplicationId, values, cancellationToken);

        values["inicio"] = offer.StartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        if (offer.ExpiresOn is { } expires)
        {
            values["fecha"] = expires.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }
    }

    private async Task ResolveContractAsync(
        Guid id, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        var contract = await db.Contracts.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (contract is null)
        {
            return;
        }

        await FillApplicationAsync(contract.ApplicationId, values, cancellationToken);
        values["fecha"] = contract.StartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// V2-028. A document review names the candidate, the type and the reason; a missing-documents
    /// notice names the candidate and the portal link. The link is built from the access id, never
    /// from the CURP, and the template never receives the identifier.
    /// </summary>
    private async Task ResolveCandidateDocumentAsync(
        Guid id,
        string templateKey,
        Dictionary<string, string> values,
        CancellationToken cancellationToken)
    {
        Cantera.Domain.Candidates.CandidateDocument? document = null;
        Guid candidateId;

        if (templateKey == NotificationKeys.CandidateDocumentsMissing)
        {
            candidateId = id;
        }
        else
        {
            document = await db.CandidateDocuments.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == id, cancellationToken);

            if (document is null)
            {
                return;
            }

            candidateId = document.CandidateId;
        }

        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == candidateId, cancellationToken);

        if (candidate is not null)
        {
            values["candidato"] = candidate.FullName;
        }

        if (document is not null)
        {
            var type = await db.DocumentTypes.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == document.DocumentTypeId, cancellationToken);

            if (type is not null)
            {
                values["documento"] = type.Name;
            }

            if (!string.IsNullOrWhiteSpace(document.ReviewReason))
            {
                values["motivo"] = document.ReviewReason;
            }
        }

        var identity = await db.CandidatePortalIdentities.AsNoTracking()
            .SingleOrDefaultAsync(row => row.CandidateId == candidateId, cancellationToken);

        if (identity is not null)
        {
            var root = configuration["App:PublicUrl"];
            var baseUrl = string.IsNullOrWhiteSpace(root) ? "https://localhost" : root.TrimEnd('/');
            values["enlace"] = $"{baseUrl}/portal?acceso={identity.AccessId:D}";
        }
    }

    private async Task FillApplicationAsync(
        Guid applicationId, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken);

        if (application is null)
        {
            return;
        }

        values["folio"] = Folio(application.Id);

        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == application.CandidateId, cancellationToken);

        if (candidate is not null)
        {
            values["candidato"] = candidate.FullName;
        }

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == application.VacancyId, cancellationToken);

        if (vacancy is not null)
        {
            values["puesto"] = vacancy.TemplateSnapshot.PositionTitle;
        }
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A notification lives inside a tenant; none is bound.");

    private static string Folio(Guid id) =>
        id.ToString("N")[^8..].ToUpperInvariant();
}
