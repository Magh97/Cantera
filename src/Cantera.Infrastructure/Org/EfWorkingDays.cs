using Cantera.Application.Abstractions;
using Cantera.Application.Offers;
using Cantera.Application.Org.Calendar;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Org;

/// <summary>V2-092. The holiday sets of the tenant, read once and reused for the whole calculation.</summary>
public sealed class EfWorkingDays(
    CanteraDbContext db,
    ICurrentTenant currentTenant) : IWorkingDays
{
    private Dictionary<Guid, HashSet<DateOnly>>? _holidays;

    public async Task<int> BetweenAsync(
        DateOnly fromDate, DateOnly toDate, Guid? organizationId, CancellationToken cancellationToken)
    {
        if (organizationId is null)
        {
            return BusinessDays.Between(fromDate, toDate);
        }

        await EnsureAsync(cancellationToken);

        return BusinessDays.Between(fromDate, toDate, _holidays!.GetValueOrDefault(organizationId.Value));
    }

    private async Task EnsureAsync(CancellationToken cancellationToken)
    {
        if (_holidays is not null)
        {
            return;
        }

        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("The working days belong to a tenant; none is bound.");

        var calendars = await db.BusinessCalendars.AsNoTracking()
            .Select(row => new { row.Id, row.OrganizationId })
            .ToListAsync(cancellationToken);

        var ids = calendars.Select(row => row.Id).ToList();

        var holidays = await db.BusinessHolidays.AsNoTracking()
            .Where(row => ids.Contains(row.CalendarId))
            .Select(row => new { row.CalendarId, row.Date })
            .ToListAsync(cancellationToken);

        var byCalendar = holidays
            .GroupBy(row => row.CalendarId)
            .ToDictionary(group => group.Key, group => group.Select(row => row.Date).ToHashSet());

        _holidays = calendars.ToDictionary(
            row => row.OrganizationId,
            row => byCalendar.GetValueOrDefault(row.Id) ?? []);
    }
}
