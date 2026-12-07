using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Domain.Contracts;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// V2-074. The signing appointment and the contract of the candidate's latest application. The
/// appointment shown is the scheduled one, or the most recent when none is scheduled.
/// </summary>
public sealed class EfPortalContractDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : IPortalContractDirectory
{
    public async Task<PortalContractView> ReadAsync(Guid candidateId, CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A portal contract is read inside a tenant; none is bound.");

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var application = await db.Applications.AsNoTracking()
            .Where(row => row.CandidateId == candidateId)
            .OrderByDescending(row => row.CurrentSince)
            .ThenByDescending(row => row.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (application is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return new PortalContractView(null, null, null);
        }

        var appointments = await db.SigningAppointments.AsNoTracking()
            .Where(row => row.ApplicationId == application.Id)
            .OrderByDescending(row => row.CreatedAt)
            .ThenByDescending(row => row.Id)
            .ToListAsync(cancellationToken);

        var appointment = appointments.FirstOrDefault(row => row.Status == SigningStatus.Scheduled)
            ?? appointments.FirstOrDefault();

        var contract = await db.Contracts.AsNoTracking()
            .SingleOrDefaultAsync(row => row.ApplicationId == application.Id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new PortalContractView(
            application.Id,
            appointment is null
                ? null
                : new PortalAppointmentView(
                    appointment.ScheduledAt,
                    SigningAppointment.WordOf(appointment.Mode),
                    appointment.Place,
                    SigningAppointment.WordOf(appointment.Status)),
            contract is null
                ? null
                : new PortalContractStateView(
                    ClosingWords.ToDatabase(contract.ContractType),
                    contract.SignatureDate,
                    contract.StartDate,
                    contract.EndDate));
    }
}
