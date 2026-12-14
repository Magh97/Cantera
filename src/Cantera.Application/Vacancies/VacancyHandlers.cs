using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Publications;
using Cantera.Application.Catalogs.Templates;
using Cantera.Application.Org;
using Cantera.Application.Org.Organizations;
using Cantera.Application.Requests;
using Cantera.Domain.Common;
using Cantera.Domain.Requests;
using Cantera.Domain.Vacancies;

namespace Cantera.Application.Vacancies;
public sealed record VacancyView(
    Guid Id,
    string Folio,
    Guid RequestId,
    Guid TemplateId,
    int TemplateVersion,
    Guid UnitId,
    Guid PositionId,
    short Openings,
    short FilledCount,
    string Visibility,
    string Status,
    DateOnly? TargetDate,
    VacancySnapshot Snapshot,
    DateTimeOffset CreatedAt)
{
    public static VacancyView From(Vacancy vacancy) => new(
        vacancy.Id,
        vacancy.Folio,
        vacancy.RequestId,
        vacancy.TemplateId,
        vacancy.TemplateVersion,
        vacancy.UnitId,
        vacancy.PositionId,
        vacancy.Openings,
        vacancy.FilledCount,
        vacancy.Visibility == VacancyVisibility.Internal ? "internal" : "external",
        StatusWord(vacancy.Status),
        vacancy.TargetDate,
        vacancy.TemplateSnapshot,
        vacancy.CreatedAt);

    public static string StatusWord(VacancyStatus status) => status switch
    {
        VacancyStatus.Open => "open",
        VacancyStatus.Paused => "paused",
        VacancyStatus.ClosedFilled => "closed_filled",
        _ => "closed_abandoned",
    };
}

public sealed record CreateVacancyCommand(
    Guid RequestId,
    short? Openings,
    DateOnly? TargetDate,
    string? Visibility);

public interface IVacancyDirectory
{
    Task<Vacancy?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<Vacancy?> FindByRequestAsync(Guid requestId, CancellationToken cancellationToken);

    Task<bool> HasChannelAsync(Guid vacancyId, Guid channelId, CancellationToken cancellationToken);

    Task<VacancyView> AddAsync(Vacancy vacancy, CancellationToken cancellationToken);

    /// <summary>
    /// The selection and its names in one call: the screen shows the channel and the template it
    /// carries, and a second query to learn what it just wrote is a query that can disagree.
    /// </summary>
    Task<VacancyChannelView> AddChannelAsync(
        VacancyChannel channel,
        Catalogs.Publications.ChannelView source,
        Catalogs.Publications.PublicationTemplateView renderedBy,
        CancellationToken cancellationToken);

    /// <summary>
    /// The row and its audit entry in one transaction. <paramref name="action"/> is the word the
    /// trail uses — pause, resume, close, update — and the adapter reads the previous row so the
    /// entry describes a change that happened rather than one somebody intended.
    /// </summary>
    Task<VacancyView> UpdateAsync(Vacancy vacancy, string action, CancellationToken cancellationToken);

    /// <summary>
    /// REQ-09. The vacancy closes and the request it came from becomes filled, in one transaction:
    /// a closed vacancy over an approved request is a search the client believes is still running.
    /// </summary>
    Task<VacancyView> CloseFilledAsync(
        Vacancy vacancy, HeadcountRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Newest first, optionally one state and one unit; <c>now</c> is passed so the age is testable.
    /// The cursor is the id of the last row of the previous page, at most <c>take</c> rows.
    /// </summary>
    Task<IReadOnlyList<VacancyListItem>> ListAsync(
        VacancyStatus? status, Guid? unitId, DateTimeOffset now, CancellationToken cancellationToken,
        Guid? cursor = null, int take = 200);

    /// <summary>V2-009. Null organizations means every organization of the tenant.</summary>
    Task<IReadOnlyList<VacancyListItem>> ListVisibleAsync(
        VacancyStatus? status,
        Guid? unitId,
        IReadOnlySet<Guid>? organizations,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        Guid? cursor = null,
        int take = 200);

    Task<VacancyDetail?> FindDetailAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>
/// JOB-01, JOB-02 and JOB-08. A vacancy is born from an approved request and the template the request
/// cites, and it is born frozen: the text is copied here and the template is never read again. A
/// template that was retired between the approval and this moment is refused with its own code,
/// because a vacancy published against a retired template is a vacancy nobody can defend.
/// </summary>
public sealed class CreateVacancyHandler(
    IRequestDirectory requests,
    ITemplateDirectory templates,
    IVacancyDirectory vacancies,
    IUnitDirectory units,
    OrganizationScopeContext visible,
    ICurrentTenant currentTenant)
{
    private const short MaximumOpenings = 50;

    public async Task<VacancyView> HandleAsync(CreateVacancyCommand command, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A vacancy is created inside a tenant; none is bound.");

        var request = await requests.FindAsync(command.RequestId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The request does not exist.", field: "requestId");

        var allowed = await visible.AllowedAsync(cancellationToken);

        if (allowed is not null)
        {
            var unit = await units.FindAsync(request.UnitId, cancellationToken);

            if (unit?.OrganizationId is not { } organizationId || !allowed.Contains(organizationId))
            {
                throw new DomainException(ErrorCodes.NotFound, "The request does not exist.", field: "requestId");
            }
        }

        if (request.Status != RequestStatus.Approved)
        {
            throw new DomainException(
                ErrorCodes.RequestStateInvalid,
                $"Only an approved request becomes a vacancy; this one is {HeadcountRequest.WordOf(request.Status)}.",
                field: "status");
        }

        request.EnsureCanBecomeVacancy();

        if (await vacancies.FindByRequestAsync(request.Id, cancellationToken) is not null)
        {
            throw new DomainException(
                ErrorCodes.RequestAlreadyConverted,
                "This request already became a vacancy.",
                field: "requestId");
        }

        var template = await templates.FindAsync(request.TemplateId, cancellationToken);
        if (template is null || !template.Active)
        {
            throw new DomainException(
                ErrorCodes.VacancyTemplateRequired,
                "The request cites a template that does not exist or was retired. A vacancy needs an active template to freeze.",
                field: "templateId");
        }

        var openings = command.Openings ?? request.Headcount;
        if (openings is < 0 or > MaximumOpenings)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"A vacancy opens between 0 and {MaximumOpenings} places.",
                field: "openings");
        }

        var vacancy = new Vacancy
        {
            TenantId = tenantId,
            RequestId = request.Id,
            TemplateId = template.Id,
            TemplateVersion = template.Version,
            TemplateSnapshot = SnapshotOf(
                template,
                (await units.FindAsync(request.UnitId, cancellationToken))?.Name ?? string.Empty),
            UnitId = request.UnitId,
            PositionId = request.PositionId,
            Openings = openings,
            Visibility = ParseVisibility(command.Visibility),
            TargetDate = command.TargetDate ?? request.TargetStartDate,
        };

        return await vacancies.AddAsync(vacancy, cancellationToken);
    }

    /// <summary>The copy JOB-02 asks for: everything a candidate reads, taken once, here.</summary>
    private static VacancySnapshot SnapshotOf(TemplateView template, string unitName) => new(
        template.Name,
        template.Purpose,
        template.Description,
        template.SalaryMin,
        template.SalaryMax,
        template.Version,
        template.Responsibilities,
        template.Skills.Select(skill => new VacancySkill(skill.Name, skill.Required)).ToList(),
        template.Documents,
        template.PositionTitle,
        unitName);

    private static VacancyVisibility ParseVisibility(string? visibility) =>
        (visibility ?? "external").Trim().ToLowerInvariant() switch
        {
            "external" => VacancyVisibility.External,
            "internal" => VacancyVisibility.Internal,
            _ => throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The visibility is 'internal' or 'external'.",
                field: "visibility"),
        };
}
