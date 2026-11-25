using Cantera.Application.Abstractions;

namespace Cantera.Api.Security;

/// <summary>
/// The account resolved for this request, put here by the guard so an endpoint does not
/// query the same rows a second time. Scoped: one per request, never shared.
/// </summary>
public sealed class CurrentSession
{
    public SessionUser? User { get; set; }

    public SessionUser Require() =>
        User ?? throw new InvalidOperationException("No session was resolved; the endpoint is not guarded.");
}
