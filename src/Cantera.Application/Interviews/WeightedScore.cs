using System.Text.Json.Nodes;
using Cantera.Domain.Common;
using Cantera.Domain.Interviews;

namespace Cantera.Application.Interviews;

/// <summary>
/// ITV-04. The five notes become one number: the weighted mean with the tenant's weights. The
/// weights must sum to 1, because a scorecard whose weights add to 0.9 is a scale that silently
/// undervalues everyone.
/// </summary>
public static class WeightedScore
{
    public static decimal Compute(JsonObject scores, IReadOnlyList<Competency> competencies)
    {
        if (competencies.Count == 0)
        {
            throw new DomainException(ErrorCodes.Conflict, "The tenant has no competencies.");
        }

        var total = competencies.Sum(competency => competency.Weight);

        if (total != 1m)
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                $"The competency weights sum to {total}, not 1.");
        }

        decimal sum = 0m;

        foreach (var competency in competencies)
        {
            var score = scores[competency.Key]?.GetValue<int>()
                ?? throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    $"The score for '{competency.Key}' is missing.",
                    field: "scores");

            if (score is < 1 or > 5)
            {
                throw new DomainException(
                    ErrorCodes.ValidationFailed,
                    $"The score for '{competency.Key}' is a whole number from 1 to 5.",
                    field: "scores");
            }

            sum += score * competency.Weight;
        }

        return decimal.Round(sum, 2, MidpointRounding.AwayFromZero);
    }
}
