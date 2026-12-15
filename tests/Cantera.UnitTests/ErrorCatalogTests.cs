using Cantera.Application.Errors;
using Cantera.Domain.Common;

namespace Cantera.UnitTests;

/// <summary>
/// S-11. A saturated or temporarily unavailable database answers 503 with its own permanent code
/// instead of a 500.
/// </summary>
public sealed class ErrorCatalogTests
{
    [Fact]
    public void Database_saturation_is_a_503_with_a_permanent_code()
    {
        Assert.Equal("DATABASE_UNAVAILABLE", ErrorCodes.DatabaseUnavailable);
        Assert.Equal(503, ErrorCatalog.StatusFor(ErrorCodes.DatabaseUnavailable));
    }
}
