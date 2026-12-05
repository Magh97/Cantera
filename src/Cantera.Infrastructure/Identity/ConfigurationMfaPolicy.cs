using Cantera.Application.Mfa;
using Microsoft.Extensions.Configuration;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// IAM-09. Enforced by default: an installation that never thinks about MFA still refuses an
/// administrator without a factor. A deployment can turn it off during a staged rollout with
/// <c>Auth:MfaRequiredForAdministrators=false</c>; the tests use that while the screens catch up.
/// </summary>
public sealed class ConfigurationMfaPolicy(IConfiguration configuration) : IMfaPolicy
{
    public bool RequiredForAdministrators =>
        !bool.TryParse(configuration["Auth:MfaRequiredForAdministrators"], out var required) || required;
}
