using Cantera.Application.Abstractions;
using Cantera.Application.Offers;
using Cantera.Domain.Common;
using Cantera.Domain.Offers;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Offers;

/// <summary>
/// T-087 and OFF-01. Reads the band the vacancy froze and writes the offer. Without a salary the
/// midpoint is the starting number; with one, the value is kept and OFF-02 decides whether it is
/// allowed.
/// </summary>
public sealed class EfOfferDirectory(CanteraDbContext db, ICurrentTenant currentTenant) : IOfferDirectory
{
    public async Task<OfferView> CreateAsync(
        Guid applicationId, CreateOfferCommand command, Guid actorId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An offer lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == application.VacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var bandMin = vacancy.TemplateSnapshot.SalaryMin;
        var bandMax = vacancy.TemplateSnapshot.SalaryMax;

        var salary = command.SalaryMonthly
            ?? decimal.Round((bandMin + bandMax) / 2m, 4, MidpointRounding.AwayFromZero);

        var offer = new Offer
        {
            TenantId = tenantId,
            ApplicationId = applicationId,
            SalaryMonthly = salary,
            StartDate = command.StartDate,
            ContractType = ClosingWords.ContractFromDatabase(command.ContractType ?? "permanent"),
            Benefits = command.Benefits,
            Status = OfferStatus.Draft,
            CreatedBy = actorId,
        };

        db.Offers.Add(offer);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(ErrorCodes.Conflict, "The application already has an offer.");
        }

        await transaction.CommitAsync(cancellationToken);

        return new OfferView(
            offer.Id,
            offer.ApplicationId,
            offer.SalaryMonthly,
            offer.StartDate,
            ClosingWords.ToDatabase(offer.ContractType),
            offer.Benefits,
            offer.BandOverrideReason,
            ClosingWords.ToDatabase(offer.Status),
            offer.ExpiresOn,
            offer.RespondedAt,
            offer.ResponseEvidence,
            bandMin,
            bandMax);
    }
}
