using System.Globalization;
using Cantera.Application.Abstractions;
using Cantera.Application.Org.Calendar;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Org;

/// <summary>
/// V2-091. The organization's calendar. The holidays are replaced in one transaction and the audit
/// keeps how many days the change left.
/// </summary>
public sealed class EfBusinessCalendarDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IClock clock) : IBusinessCalendarDirectory
{
    public async Task<BusinessCalendarView> ReadAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        await EnsureOrganizationAsync(organizationId, cancellationToken);

        var calendar = await db.BusinessCalendars.AsNoTracking()
            .SingleOrDefaultAsync(row => row.OrganizationId == organizationId, cancellationToken);

        if (calendar is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return new BusinessCalendarView(organizationId, [], null);
        }

        var holidays = await db.BusinessHolidays.AsNoTracking()
            .Where(row => row.CalendarId == calendar.Id)
            .OrderBy(row => row.Date)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return View(calendar, holidays);
    }

    public async Task<BusinessCalendarView> ReplaceAsync(
        Guid organizationId, IReadOnlyCollection<BusinessHolidayDraft> holidays, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        await EnsureOrganizationAsync(organizationId, cancellationToken);

        var calendar = await db.BusinessCalendars
            .SingleOrDefaultAsync(row => row.OrganizationId == organizationId, cancellationToken);

        if (calendar is null)
        {
            calendar = new BusinessCalendar
            {
                TenantId = TenantId(),
                OrganizationId = organizationId,
                CreatedAt = now,
                UpdatedAt = now,
            };

            db.BusinessCalendars.Add(calendar);
        }
        else
        {
            calendar.UpdatedAt = now;
        }

        var existing = await db.BusinessHolidays
            .Where(row => row.CalendarId == calendar.Id)
            .ToListAsync(cancellationToken);

        db.BusinessHolidays.RemoveRange(existing);

        foreach (var holiday in holidays)
        {
            db.BusinessHolidays.Add(new BusinessHoliday
            {
                TenantId = TenantId(),
                CalendarId = calendar.Id,
                Date = DateOnly.Parse(holiday.Date!, CultureInfo.InvariantCulture),
                Name = (holiday.Name ?? string.Empty).Trim(),
            });
        }

        await audit.WriteAsync(
            entity: "business_calendar",
            entityId: calendar.Id,
            action: "update",
            before: new { holidays = existing.Count },
            after: new { holidays = holidays.Count },
            reason: null,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var rows = holidays
            .Select(row => new BusinessHolidayView(DateOnly.Parse(row.Date!, CultureInfo.InvariantCulture), (row.Name ?? string.Empty).Trim()))
            .OrderBy(row => row.Date)
            .ToList();

        return new BusinessCalendarView(organizationId, rows, now);
    }

    private async Task EnsureOrganizationAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var exists = await db.Organizations.AsNoTracking()
            .AnyAsync(row => row.Id == organizationId, cancellationToken);

        if (!exists)
        {
            throw new DomainException(ErrorCodes.NotFound, "The organization does not exist.");
        }
    }

    private static BusinessCalendarView View(BusinessCalendar calendar, IReadOnlyList<BusinessHoliday> holidays) =>
        new(
            calendar.OrganizationId,
            holidays.Select(row => new BusinessHolidayView(row.Date, row.Name)).ToList(),
            calendar.UpdatedAt);

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A business calendar lives inside a tenant; none is bound.");
}
