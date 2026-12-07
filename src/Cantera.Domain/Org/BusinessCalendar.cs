namespace Cantera.Domain.Org;

/// <summary>
/// V2-091. The working calendar of one business organization: Saturday and Sunday never count and
/// the holidays are the days the tenant adds. A missing calendar means weekends only.
/// </summary>
public sealed class BusinessCalendar
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid OrganizationId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>V2-091. One non-working day of an organization's calendar.</summary>
public sealed class BusinessHoliday
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid CalendarId { get; set; }

    public DateOnly Date { get; set; }

    public string Name { get; set; } = string.Empty;
}
