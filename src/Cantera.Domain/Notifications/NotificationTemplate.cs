namespace Cantera.Domain.Notifications;

/// <summary>
/// NOT-01. One email template per tenant, key and locale. The body carries `{variable}` tokens; the
/// renderer replaces the ones it knows and leaves the rest visible, because an empty string hides a
/// broken template while a visible token sends the reader to the right place.
/// </summary>
public sealed class NotificationTemplate
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Locale { get; set; } = "es-MX";

    public string Subject { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public bool Active { get; set; } = true;
}
