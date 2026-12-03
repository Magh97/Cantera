using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Publications;
using Cantera.Application.Vacancies;
using Cantera.Domain.Common;
using Cantera.Domain.Vacancies;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Cantera.Infrastructure.Vacancies;

/// <summary>
/// Vacancies, inside the tenant the guard bound. The unique index on the request is the authority
/// for "one request, one vacancy", and the one on (vacancy, channel) for "one selection per channel";
/// this adapter turns their refusals into the codes the contract declares, so two simultaneous calls
/// cannot both win.
/// </summary>
public sealed class EfVacancyDirectory(CanteraDbContext db, ICurrentTenant currentTenant) : IVacancyDirectory
{
    public async Task<Vacancy?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var vacancy = await db.Vacancies
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return vacancy;
    }

    public async Task<Vacancy?> FindByRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var vacancy = await db.Vacancies
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.RequestId == requestId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return vacancy;
    }

    public async Task<bool> HasChannelAsync(Guid vacancyId, Guid channelId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var found = await db.VacancyChannels
            .AsNoTracking()
            .AnyAsync(
                channel => channel.VacancyId == vacancyId && channel.ChannelId == channelId,
                cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return found;
    }

    public async Task<VacancyView> AddAsync(Vacancy vacancy, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.Vacancies.Add(vacancy);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (
            failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.RequestAlreadyConverted,
                "This request already became a vacancy.",
                field: "requestId");
        }

        await transaction.CommitAsync(cancellationToken);
        return VacancyView.From(vacancy);
    }

    public async Task<VacancyChannelView> AddChannelAsync(
        VacancyChannel channel,
        ChannelView source,
        PublicationTemplateView renderedBy,
        CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.VacancyChannels.Add(channel);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (
            failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "That channel is already selected for this vacancy.",
                field: "channelId");
        }

        await transaction.CommitAsync(cancellationToken);
        return VacancyChannelView.From(channel, source, renderedBy);
    }

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A vacancy is written inside a tenant; none is bound.");

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenantId, cancellationToken);

        return transaction;
    }
}
