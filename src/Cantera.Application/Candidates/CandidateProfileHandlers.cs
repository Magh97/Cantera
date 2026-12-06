using Cantera.Domain.Candidates;

namespace Cantera.Application.Candidates;

/// <summary>V2-011. The personal record as an authorized reader receives it.</summary>
public sealed record CandidateProfileView(
    Guid CandidateId,
    string Curp,
    string CurpMasked,
    string Nss,
    DateOnly BirthDate,
    string Street,
    string ExteriorNumber,
    string? InteriorNumber,
    string Neighborhood,
    string City,
    string State,
    string PostalCode,
    string EmergencyName,
    string EmergencyRelationship,
    string EmergencyPhone,
    DateTimeOffset UpdatedAt);

/// <summary>
/// V2-011. The profile has one row per candidate. The write validates the raw data in the domain
/// and stores the hash and the ciphertext; a candidate without a profile gets one on the first save,
/// and a second save updates the same row.
/// </summary>
public interface ICandidateProfileDirectory
{
    Task<CandidateProfileView?> GetAsync(Guid candidateId, CancellationToken cancellationToken);

    Task<CandidateProfileView> SaveAsync(
        Guid candidateId, CandidateProfileData data, CancellationToken cancellationToken);
}
