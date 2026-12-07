using Cantera.Application.Abstractions;
using Cantera.Application.Clients;
using Cantera.Domain.Clients;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Clients;

/// <summary>V2-116 and V2-118. The placement reads and the client fee profile.</summary>
public sealed class EfPlacementDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IClock clock) : IPlacementDirectory, IClientProfileDirectory, IClientReportDirectory
{
    public async Task<IReadOnlyList<ClientReportRow>> ReadAsync(
        DateOnly? from, DateOnly? toDate, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var submissions = await db.ClientSubmissions.AsNoTracking().ToListAsync(cancellationToken);
        var placements = await db.Placements.AsNoTracking().ToListAsync(cancellationToken);
        var organizations = await db.Organizations.AsNoTracking()
            .Where(row => row.Kind == Domain.Org.OrganizationKinds.Client)
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);

        if (from is { } start)
        {
            submissions = submissions.Where(row => DateOnly.FromDateTime(row.SentAt.UtcDateTime) >= start).ToList();
            placements = placements.Where(row => row.StartDate >= start).ToList();
        }

        if (toDate is { } end)
        {
            submissions = submissions.Where(row => DateOnly.FromDateTime(row.SentAt.UtcDateTime) <= end).ToList();
            placements = placements.Where(row => row.StartDate <= end).ToList();
        }

        var rows = organizations.Keys
            .Select(id =>
            {
                var own = submissions.Where(row => row.OrganizationId == id).ToList();
                var placed = placements.Where(row => row.OrganizationId == id).ToList();

                return new ClientReportRow(
                    id,
                    organizations[id],
                    own.Count,
                    own.Count(row => row.Status == ClientSubmissionStatus.Accepted),
                    own.Count(row => row.Status == ClientSubmissionStatus.Rejected),
                    placed.Count,
                    placed.Where(row => row.FeeStatus == "pending").Sum(row => row.FeeAmount),
                    placed.Where(row => row.FeeStatus == "paid").Sum(row => row.FeeAmount));
            })
            .OrderByDescending(row => row.Sent)
            .ThenBy(row => row.OrganizationName)
            .ToList();

        await transaction.CommitAsync(cancellationToken);
        return rows;
    }
    public async Task<IReadOnlyList<PlacementView>> ListAsync(
        Guid? organizationId, DateOnly? from, DateOnly? toDate, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var query =
            from placement in db.Placements.AsNoTracking()
            join client in db.Organizations.AsNoTracking()
                on placement.OrganizationId equals client.Id
            join candidate in db.Candidates.AsNoTracking() on placement.CandidateId equals candidate.Id
            join vacancy in db.Vacancies.AsNoTracking() on placement.VacancyId equals vacancy.Id
            select new
            {
                placement,
                OrganizationName = client.Name,
                CandidateName = candidate.FullName,
                Vacancy = vacancy,
            };

        if (organizationId is { } organization)
        {
            query = query.Where(row => row.placement.OrganizationId == organization);
        }

        if (from is { } start)
        {
            query = query.Where(row => row.placement.StartDate >= start);
        }

        if (toDate is { } end)
        {
            query = query.Where(row => row.placement.StartDate <= end);
        }

        var rows = await query
            .OrderByDescending(row => row.placement.CreatedAt)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return rows.Select(row => View(
            row.placement,
            row.OrganizationName,
            row.CandidateName,
            row.Vacancy.TemplateSnapshot.Name)).ToList();
    }

    public async Task<PlacementView?> ReadForApplicationAsync(
        Guid applicationId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var row = await (
            from placement in db.Placements.AsNoTracking()
            join client in db.Organizations.AsNoTracking()
                on placement.OrganizationId equals client.Id
            join candidate in db.Candidates.AsNoTracking() on placement.CandidateId equals candidate.Id
            join vacancy in db.Vacancies.AsNoTracking() on placement.VacancyId equals vacancy.Id
            where placement.ApplicationId == applicationId
            select new
            {
                placement,
                OrganizationName = client.Name,
                CandidateName = candidate.FullName,
                Vacancy = vacancy,
            }).SingleOrDefaultAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return row is null
            ? null
            : View(row.placement, row.OrganizationName, row.CandidateName, row.Vacancy.TemplateSnapshot.Name);
    }

    public async Task<PlacementView> SetFeeStatusAsync(
        Guid id, string? status, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var placement = await db.Placements
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The placement does not exist.");

        placement.FeeStatus = status!;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await ReadForApplicationAsync(placement.ApplicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The placement does not exist.");
    }

    public async Task<ClientProfileView> ReadAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var organization = await db.Organizations.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == organizationId, cancellationToken);

        if (organization is null)
        {
            throw new DomainException(ErrorCodes.NotFound, "The organization does not exist.");
        }

        var profile = await db.ClientProfiles.AsNoTracking()
            .SingleOrDefaultAsync(row => row.OrganizationId == organizationId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new ClientProfileView(
            organization.Id,
            profile?.FeePercentage ?? 15m,
            profile?.ContactName,
            profile?.ContactEmail);
    }

    public async Task<ClientProfileView> SaveAsync(
        Guid organizationId, ClientProfileCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var organization = await db.Organizations.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == organizationId, cancellationToken);

        if (organization is null)
        {
            throw new DomainException(ErrorCodes.NotFound, "The organization does not exist.");
        }

        var profile = await db.ClientProfiles
            .SingleOrDefaultAsync(row => row.OrganizationId == organizationId, cancellationToken);

        if (profile is null)
        {
            profile = new ClientProfile
            {
                TenantId = TenantId(),
                OrganizationId = organizationId,
            };

            db.ClientProfiles.Add(profile);
        }

        if (command.FeePercentage is { } percentage)
        {
            profile.FeePercentage = percentage;
        }

        profile.ContactName = string.IsNullOrWhiteSpace(command.ContactName)
            ? profile.ContactName
            : command.ContactName.Trim();
        profile.ContactEmail = string.IsNullOrWhiteSpace(command.ContactEmail)
            ? profile.ContactEmail
            : command.ContactEmail.Trim();
        profile.UpdatedAt = clock.UtcNow;

        await audit.WriteAsync(
            entity: "client_profile",
            entityId: profile.Id,
            action: "update",
            before: null,
            after: new { feePercentage = profile.FeePercentage },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new ClientProfileView(
            organizationId, profile.FeePercentage, profile.ContactName, profile.ContactEmail);
    }

    private static PlacementView View(
        Placement placement,
        string organizationName,
        string candidateName,
        string vacancyTitle) => new(
        placement.Id,
        placement.ApplicationId,
        placement.OrganizationId,
        organizationName,
        candidateName,
        vacancyTitle,
        placement.StartDate,
        placement.SalaryMonthly,
        placement.FeePercentage,
        placement.FeeAmount,
        placement.FeeStatus,
        placement.CreatedAt);

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A placement lives inside a tenant; none is bound.");
}
