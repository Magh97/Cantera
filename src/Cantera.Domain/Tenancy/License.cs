namespace Cantera.Domain.Tenancy;

/// <summary>
/// TEN-05. The activation record: what the installation accepted, when, and the signature that
/// proves it. The file on disk stays authoritative for sign-in; this row is the durable record
/// an operator and support can read, and it survives the file being replaced.
/// </summary>
public sealed class License
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    /// <summary>The vendor's serial for this licence, read from the signed payload.</summary>
    public string LicenseKey { get; set; } = string.Empty;

    public int Seats { get; set; }

    public DateOnly IssuedAt { get; set; }

    public DateOnly? ExpiresAt { get; set; }

    public byte[] Signature { get; set; } = [];

    public DateTimeOffset? ActivatedAt { get; set; }
}
