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
public sealed class EfOfferDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit) : IOfferDirectory
{
    public async Task<OfferView> CreateAsync(
        Guid applicationId,
        CreateOfferCommand command,
        Guid actorId,
        bool canOverride,
        CancellationToken cancellationToken)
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

        if (salary < bandMin || salary > bandMax)
        {
            if (!canOverride)
            {
                throw new DomainException(
                    ErrorCodes.OfferOutOfBand,
                    $"The salary {salary} is outside the band {bandMin} to {bandMax}.",
                    field: "salaryMonthly");
            }

            if (string.IsNullOrWhiteSpace(command.OverrideReason))
            {
                throw new DomainException(
                    ErrorCodes.OfferOutOfBand,
                    "A salary outside the band needs the approver's written reason.",
                    field: "overrideReason");
            }
        }

        var offer = new Offer
        {
            TenantId = tenantId,
            ApplicationId = applicationId,
            SalaryMonthly = salary,
            StartDate = command.StartDate,
            ContractType = ClosingWords.ContractFromDatabase(command.ContractType ?? "permanent"),
            Benefits = command.Benefits,
            BandOverrideReason = salary < bandMin || salary > bandMax ? command.OverrideReason : null,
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

        if (offer.BandOverrideReason is not null)
        {
            await audit.WriteAsync(
                "offer",
                offer.Id,
                "band_override",
                null,
                new { Salary = offer.SalaryMonthly, BandMin = bandMin, BandMax = bandMax },
                offer.BandOverrideReason,
                cancellationToken);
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
