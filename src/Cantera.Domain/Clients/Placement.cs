namespace Cantera.Domain.Clients;

/// <summary>
/// V2-115 and V2-117. The hire that came from a submission: the agency places a candidate in a
/// client organization and the fee keeps the percentage of the client when it was calculated.
/// </summary>
public sealed class Placement
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    public Guid SubmissionId { get; set; }

    public Guid OrganizationId { get; set; }

    public Guid CandidateId { get; set; }

    public Guid VacancyId { get; set; }

    public DateOnly StartDate { get; set; }

    public decimal SalaryMonthly { get; set; }

    public decimal FeePercentage { get; set; }

    public decimal FeeAmount { get; set; }

    public string FeeStatus { get; set; } = "pending";

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>V2-122. The client organization's commercial settings: the fee percentage.</summary>
public sealed class ClientProfile
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid OrganizationId { get; set; }

    public decimal FeePercentage { get; set; } = 15m;

    public string? ContactName { get; set; }

    public string? ContactEmail { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
