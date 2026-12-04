namespace Cantera.Domain.Candidates;

/// <summary>
/// CAN-04. One acceptance of one version of the privacy notice: when it was accepted and the
/// evidence that it was. A second acceptance of the same version is not a second consent, which is
/// why the pair is unique — the person accepted it once, and repeating it changes nothing.
/// </summary>
public sealed class CandidateConsent
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid CandidateId { get; set; }

    /// <summary>The notice text the person read. A new wording is a new version and a new row.</summary>
    public string NoticeVersion { get; set; } = string.Empty;

    public DateTimeOffset AcceptedAt { get; set; }

    /// <summary>What was shown and how it was accepted, kept so consent can be proven later.</summary>
    public string Evidence { get; set; } = string.Empty;
}
