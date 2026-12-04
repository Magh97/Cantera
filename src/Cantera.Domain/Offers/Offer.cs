namespace Cantera.Domain.Offers;

/// <summary>OFF-01. The four kinds of contract an offer may propose.</summary>
public enum ContractType
{
    Permanent,
    Temporary,
    Internship,
    Other,
}

public enum OfferStatus
{
    Draft,
    Extended,
    Accepted,
    Declined,
    Expired,
}

/// <summary>
/// OFF-01 to OFF-04. One offer per application. The salary, the start date, the type and the
/// benefits are the letter; the override reason is the proof that somebody with the authority
/// approved a number outside the band; the expiry and the response are how the offer ends.
/// </summary>
public sealed class Offer
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    public decimal SalaryMonthly { get; set; }

    public DateOnly StartDate { get; set; }

    public ContractType ContractType { get; set; } = ContractType.Permanent;

    public string? Benefits { get; set; }

    /// <summary>OFF-02. Written reason when an Aprobador approves a salary outside the band.</summary>
    public string? BandOverrideReason { get; set; }

    public OfferStatus Status { get; set; } = OfferStatus.Draft;

    public DateOnly? ExpiresOn { get; set; }

    public DateTimeOffset? RespondedAt { get; set; }

    public string? ResponseEvidence { get; set; }

    public Guid CreatedBy { get; set; }
}
