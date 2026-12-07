using Cantera.Domain.Offers;

namespace Cantera.Domain.Contracts;

/// <summary>
/// CTR-04 and CTR-07. The signed contract of one application. The hash is the one computed when it
/// was registered; CTR-05 compares the file against it later and refuses to pretend they match.
/// </summary>
public sealed class Contract
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    /// <summary>V2-073. The template the signed contract was written against, when the tenant keeps one.</summary>
    public Guid? ContractTemplateId { get; set; }

    public Guid FileId { get; set; }

    public string ContentHash { get; set; } = string.Empty;

    public DateOnly SignatureDate { get; set; }

    public string SignerName { get; set; } = string.Empty;

    public ContractType ContractType { get; set; } = ContractType.Permanent;

    public DateOnly StartDate { get; set; }

    /// <summary>V2-075. The last day of a temporary contract; null for the open-ended types.</summary>
    public DateOnly? EndDate { get; set; }

    public Guid RegisteredBy { get; set; }

    public DateTimeOffset RegisteredAt { get; private set; }
}

/// <summary>
/// CTR-02. One uploaded hiring document, versioned per type: a second file of the same type is
/// version 2 and does not overwrite the first, because "the corrected document" must be provable.
/// </summary>
public sealed class HiringDocument
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    public Guid DocumentTypeId { get; set; }

    public Guid FileId { get; set; }

    public short Version { get; set; } = 1;

    public Guid UploadedBy { get; set; }

    public DateTimeOffset UploadedAt { get; private set; }
}
