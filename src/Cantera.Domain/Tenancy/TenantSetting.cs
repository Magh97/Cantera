namespace Cantera.Domain.Tenancy;

/// <summary>
/// Operational settings that must change without a deploy (TEN-03). Secrets are
/// stored encrypted in <c>bytea</c>; nothing here is written to appsettings.
/// </summary>
public sealed class TenantSetting
{
    public Guid TenantId { get; set; }

    public short OfferValidityDays { get; set; } = 5;

    public short RetentionMonths { get; set; } = 24;

    public short SlaBusinessDays { get; set; } = 5;

    public short ApprovalLevels { get; set; } = 2;

    public string? MailboxHost { get; set; }

    public int? MailboxPort { get; set; }

    public string? MailboxUser { get; set; }

    public byte[]? MailboxSecretEncrypted { get; set; }

    public string? SmtpHost { get; set; }

    public int? SmtpPort { get; set; }

    public string? SmtpUser { get; set; }

    public byte[]? SmtpSecretEncrypted { get; set; }

    public string? SmtpSender { get; set; }

    public string? SmtpReplyTo { get; set; }

    public long StorageQuotaBytes { get; set; } = 10_737_418_240;

    public short BackupHour { get; set; } = 2;

    public string? BackupDestination { get; set; }

    /// <summary>OFF-05. The tenant's letter template; null falls back to the built-in layout.</summary>
    public string? OfferLetterTemplate { get; set; }

    /// <summary>IAM-08. The tenant's directory; all three null means local sign-in only.</summary>
    public string? OidcIssuer { get; set; }

    public string? OidcClientId { get; set; }

    public byte[]? OidcSecretEncrypted { get; set; }
}
