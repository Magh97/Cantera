using System.Text.Json.Nodes;

namespace Cantera.Domain.Interviews;

/// <summary>
/// ITV-03 and ITV-04. One interviewer's feedback at one version. The scores are a JSON object keyed
/// by competency so the five weights can change without a migration; the weighted score is stored
/// beside them because the comparison must not recompute with different weights tomorrow.
/// </summary>
public sealed class InterviewFeedback
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid InterviewId { get; set; }

    public Guid InterviewerId { get; set; }

    /// <summary>Starts at 1 and grows on every resubmission; the previous version stays readable.</summary>
    public short Version { get; set; } = 1;

    public JsonObject Scores { get; set; } = [];

    public decimal? WeightedScore { get; set; }

    public Recommendation Recommendation { get; set; } = Recommendation.Undecided;

    public string? Comment { get; set; }

    public DateTimeOffset SubmittedAt { get; private set; }
}
