using System.Globalization;
using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Application.Offers;
using Cantera.Domain.Common;
using Cantera.Domain.Offers;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Cantera.Infrastructure.Offers;

/// <summary>
/// T-087 and OFF-01. Reads the band the vacancy froze and writes the offer. Without a salary the
/// midpoint is the starting number; with one, the value is kept and OFF-02 decides whether it is
/// allowed.
/// </summary>
public sealed class EfOfferDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IClock clock,
    INotifier notifier,
    IProcessEventWriter? processEvents = null) : IOfferDirectory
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

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "offer",
                entityId: offer.Id,
                action: "offer.created",
                organizationId: null,
                data: new { applicationId, salary = offer.SalaryMonthly, startDate = offer.StartDate },
                cancellationToken);
        }

        var created = await ViewForAsync(offer, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return created;
    }

    public async Task<OfferView> ReadAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An offer lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var offer = await db.Offers.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.ApplicationId == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application has no offer.");

        var view = await ViewForAsync(offer, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return view;
    }

    public async Task<OfferView> ReadByIdAsync(Guid offerId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An offer lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var offer = await db.Offers.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == offerId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The offer does not exist.");

        var view = await ViewForAsync(offer, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return view;
    }

    private async Task<OfferView> ViewForAsync(Offer offer, CancellationToken cancellationToken)
    {
        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == offer.ApplicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == application.VacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var candidateName = await db.Candidates.AsNoTracking()
            .Where(candidate => candidate.Id == application.CandidateId)
            .Select(candidate => candidate.FullName)
            .SingleOrDefaultAsync(cancellationToken);

        return View(offer, vacancy.TemplateSnapshot.SalaryMin, vacancy.TemplateSnapshot.SalaryMax, candidateName);
    }

    public async Task<OfferView> ExtendAsync(
        Guid offerId, DateOnly? expiresOn, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An offer lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var offer = await db.Offers
            .SingleOrDefaultAsync(candidate => candidate.Id == offerId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The offer does not exist.");

        if (offer.Status is OfferStatus.Accepted or OfferStatus.Declined or OfferStatus.Expired)
        {
            throw new DomainException(ErrorCodes.Conflict, "The offer has already ended.");
        }

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == offer.ApplicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == application.VacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

        if (expiresOn is { } requested && requested < today)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The expiry cannot be in the past.", field: "expiresOn");
        }

        var settings = await db.TenantSettings.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.TenantId == tenantId, cancellationToken);

        var validityDays = settings?.OfferValidityDays ?? 5;

        offer.ExpiresOn = expiresOn ?? BusinessDays.Add(today, validityDays);
        offer.Status = OfferStatus.Extended;

        await db.SaveChangesAsync(cancellationToken);

        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == application.CandidateId, cancellationToken);

        if (candidate is not null)
        {
            await notifier.QueueAsync(
                [new RequestNotification(NotificationKeys.OfferExtended, candidate.Email, offer.Id)],
                cancellationToken);
        }

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "offer",
                entityId: offer.Id,
                action: "offer.extended",
                organizationId: null,
                data: new { applicationId = offer.ApplicationId, expiresOn = offer.ExpiresOn },
                cancellationToken);
        }

        var extended = await ViewForAsync(offer, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return extended;
    }

    public async Task<OfferView> RespondAsync(
        Guid offerId, string response, string evidence, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An offer lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var offer = await db.Offers
            .SingleOrDefaultAsync(candidate => candidate.Id == offerId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The offer does not exist.");

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == offer.ApplicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == application.VacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var bandMin = vacancy.TemplateSnapshot.SalaryMin;
        var bandMax = vacancy.TemplateSnapshot.SalaryMax;

        if (offer.Status == OfferStatus.Expired)
        {
            throw new DomainException(ErrorCodes.OfferExpired, "The offer has expired.");
        }

        if (offer.Status is OfferStatus.Accepted or OfferStatus.Declined)
        {
            throw new DomainException(ErrorCodes.Conflict, "The offer already has a response.");
        }

        if (offer.Status != OfferStatus.Extended || offer.ExpiresOn is null)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The offer must be extended before a response.", field: "status");
        }

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

        if (today > offer.ExpiresOn.Value)
        {
            offer.Status = OfferStatus.Expired;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            throw new DomainException(ErrorCodes.OfferExpired, "The offer expired before the response.");
        }

        offer.Status = response == "accepted" ? OfferStatus.Accepted : OfferStatus.Declined;
        offer.RespondedAt = clock.UtcNow;
        offer.ResponseEvidence = evidence;

        if (processEvents is not null)
        {
            await processEvents.WriteAsync(
                entity: "offer",
                entityId: offer.Id,
                action: "offer.responded",
                organizationId: null,
                data: new { applicationId = offer.ApplicationId, response, evidence },
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        var responded = await ViewForAsync(offer, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return responded;
    }

    public async Task<OfferLetter> LetterAsync(Guid offerId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An offer lives inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var offer = await db.Offers.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == offerId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The offer does not exist.");

        if (offer.Status == OfferStatus.Draft)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The letter exists once the offer is extended.", field: "status");
        }

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == offer.ApplicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var vacancy = await db.Vacancies.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == application.VacancyId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The vacancy does not exist.");

        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == application.CandidateId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The candidate does not exist.");

        var tenant = await db.Tenants.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == tenantId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The tenant does not exist.");

        var settings = await db.TenantSettings.AsNoTracking()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken);

        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["candidato"] = candidate.FullName,
            ["empresa"] = tenant.LegalName,
            ["puesto"] = vacancy.TemplateSnapshot.PositionTitle,
            ["unidad"] = vacancy.TemplateSnapshot.UnitName,
            ["salario"] = $"{tenant.Currency} {offer.SalaryMonthly.ToString("N2", CultureInfo.InvariantCulture)}",
            ["inicio"] = offer.StartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            ["tipo"] = TypeWords(offer.ContractType),
            ["beneficios"] = string.IsNullOrWhiteSpace(offer.Benefits) ? "No especificados" : offer.Benefits,
            ["vence"] = offer.ExpiresOn?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "Sin vencimiento",
        };

        var text = OfferLetterTemplate.Render(
            settings?.OfferLetterTemplate ?? OfferLetterTemplate.Default, values);

        await transaction.CommitAsync(cancellationToken);

        QuestPDF.Settings.License = LicenseType.Community;

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(48);
                page.DefaultTextStyle(style => style.FontSize(11).LineHeight(1.4f));

                page.Header()
                    .PaddingBottom(16)
                    .Text("Carta de oferta")
                    .FontSize(18)
                    .SemiBold();

                page.Content().Text(text);

                page.Footer()
                    .AlignCenter()
                    .Text($"{tenant.LegalName} · {DateTimeOffset.UtcNow:dd/MM/yyyy}")
                    .FontSize(8)
                    .FontColor(Colors.Grey.Medium);
            });
        });

        return new OfferLetter(document.GeneratePdf(), $"carta-oferta-{offer.Id:N}.pdf");
    }

    private static string TypeWords(ContractType type) => type switch
    {
        ContractType.Permanent => "Permanente",
        ContractType.Temporary => "Temporal",
        ContractType.Internship => "Prácticas",
        _ => "Otro",
    };

    private static OfferView View(Offer offer, decimal bandMin, decimal bandMax, string? candidateName) =>
        new(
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
            bandMax,
            candidateName);
}
