using Cantera.Api.Errors;
using Cantera.Application.Abstractions;
using Cantera.Application.Candidates;
using Cantera.Application.Errors;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Microsoft.AspNetCore.Authorization;

namespace Cantera.Api.Security;

/// <summary>
/// V2-013. The candidate resolved from a portal token, put here by the portal guard. Scoped and
/// separate from <see cref="CurrentSession"/>: a portal request never becomes a user session.
/// </summary>
public sealed class CurrentPortalSession
{
    public PortalTicketClaims? Claims { get; set; }

    public PortalTicketClaims Require() =>
        Claims ?? throw new InvalidOperationException("No portal session was resolved; the endpoint is not guarded.");
}

/// <summary>
/// V2-013. The door of the portal group. It validates the bearer with the portal audience, matches
/// the host tenant and binds it, then hands the candidate to the endpoint. An internal token fails
/// the audience check here; a portal token fails the internal bearer validation because its
/// audience is not the API one. Neither can cross.
/// </summary>
public sealed class PortalGuardFilter(
    CurrentPortalSession session,
    ISessionTokens tokens,
    ITenantResolver tenantResolver,
    ITenantContext tenantContext,
    ITenantBinder tenantBinder,
    ICandidatePortalIdentityDirectory identities,
    IClock clock,
    ILogger<PortalGuardFilter> logger) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var endpoint = http.GetEndpoint();

        if (endpoint?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            return await next(context);
        }

        if (endpoint?.Metadata.GetMetadata<PortalSessionOnly>() is null)
        {
            logger.LogError(
                "Endpoint {Endpoint} declares no portal guard. The inventory test should have failed the build.",
                endpoint?.DisplayName ?? http.Request.Path);
            return Refusal(http, ErrorCodes.Unauthorized, "This endpoint declares no access rule.");
        }

        var claims = await tokens.ValidatePortalAsync(Bearer(http));

        if (claims is null)
        {
            return Refusal(http, ErrorCodes.Unauthorized, "The portal session is not valid.");
        }

        var hostTenant = await tenantResolver.ResolveAsync(tenantContext.Host, http.RequestAborted);

        if (hostTenant is null)
        {
            return Refusal(http, ErrorCodes.TenantNotFound, "This host is not configured for a tenant.");
        }

        if (hostTenant.Id != claims.TenantId)
        {
            return Refusal(http, ErrorCodes.Unauthorized, "This portal session belongs to another tenant.");
        }

        tenantBinder.Bind(claims.TenantId);

        // S-06. A reissued link changes the access id, and an expired or locked identity stops
        // working even if its old signed token has not expired yet. Test helpers that mint a bare
        // portal token carry no access id; the portal auth endpoint always signs the real one.
        if (claims.AccessId != Guid.Empty)
        {
            var identity = await identities.GetAsync(claims.CandidateId, http.RequestAborted);
            var now = clock.UtcNow;

            if (identity is null
                || identity.AccessId != claims.AccessId
                || identity.ExpiresAt <= now
                || (identity.LockedUntil is { } lockedUntil && lockedUntil > now))
            {
                return Refusal(http, ErrorCodes.Unauthorized, "The portal session is no longer valid.");
            }
        }

        session.Claims = claims;

        return await next(context);
    }

    private static string? Bearer(HttpContext http)
    {
        var header = http.Request.Headers.Authorization.ToString();

        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? header["Bearer ".Length..].Trim()
            : null;
    }

    private static IResult Refusal(HttpContext http, string code, string message) =>
        Results.Json(ApiError.Of(http, code, message), statusCode: ErrorCatalog.StatusFor(code));
}
