using Cantera.Api.Security;
using Cantera.Application.Iam.Oidc;
using Cantera.Domain.Common;
using Microsoft.AspNetCore.Http;

namespace Cantera.Api.Endpoints;

/// <summary>
/// IAM-08. The directory flow: status for the login button, start for the redirect, callback for the
/// code and exchange for the one-time ticket. None of the four keeps a session token in a URL.
/// </summary>
public static class OidcEndpoints
{
    private sealed record ExchangeRequest(string? Ticket);

    public static IEndpointRouteBuilder MapOidcEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/auth/oidc").WithTags("Auth");

        group.MapGet("/status", async (
                AnonymousTenant tenant,
                OidcStatusHandler handler,
                CancellationToken cancellationToken) =>
            {
                await tenant.RequireAsync(cancellationToken);
                return Results.Ok(new { enabled = await handler.HandleAsync(cancellationToken) });
            })
            .WithName("auth.oidc.status")
            .WithSummary("Whether this tenant has a directory configured")
            .RequireRateLimiting("auth")
            .AllowAnonymous();

        group.MapGet("/start", async (
                HttpContext http,
                IConfiguration configuration,
                string? origin,
                AnonymousTenant tenant,
                StartOidcHandler handler,
                CancellationToken cancellationToken) =>
            {
                await tenant.RequireAsync(cancellationToken);
                return Results.Redirect(await handler.HandleAsync(
                    RedirectUri(http, configuration, origin), cancellationToken));
            })
            .WithName("auth.oidc.start")
            .WithSummary("Redirect to the tenant's directory with state, nonce and PKCE")
            .RequireRateLimiting("auth")
            .AllowAnonymous();

        group.MapGet("/callback", async (
                string? code,
                string? state,
                AnonymousTenant tenant,
                CompleteOidcHandler handler,
                CancellationToken cancellationToken) =>
            {
                await tenant.RequireAsync(cancellationToken);

                try
                {
                    var ticket = await handler.HandleAsync(code, state, cancellationToken);

                    // S-14. The ticket travels in the fragment: the browser never sends it to the
                    // server or proxy request logs, and the login screen strips it from the bar.
                    return Results.Redirect($"/#oidc_ticket={Uri.EscapeDataString(ticket)}");
                }
                catch (DomainException failure)
                {
                    // The browser is the client: an error code in the URL is what the login screen
                    // can show, and no provider detail travels in it.
                    return Results.Redirect($"/#oidc_error={Uri.EscapeDataString(failure.Code)}");
                }
            })
            .WithName("auth.oidc.callback")
            .WithSummary("Validate the directory response and leave a one-time ticket")
            .RequireRateLimiting("auth")
            .AllowAnonymous();

        group.MapPost("/exchange", async (
                HttpContext http,
                ExchangeRequest request,
                AnonymousTenant tenant,
                ExchangeOidcHandler handler,
                CancellationToken cancellationToken) =>
            {
                await tenant.RequireAsync(cancellationToken);
                var result = await handler.HandleAsync(request.Ticket, cancellationToken);

                if (result.Session is { } session)
                {
                    RefreshCookie.Write(http, session.RefreshToken);
                }

                return Results.Ok(new
                {
                    accessToken = result.Session?.AccessToken,
                    expiresIn = result.Session?.ExpiresIn,
                    mfaRequired = result.MfaChallenge is not null,
                    mfaChallenge = result.MfaChallenge,
                    mfaExpiresIn = result.MfaExpiresIn,
                });
            })
            .WithName("auth.oidc.exchange")
            .WithSummary("Consume the one-time ticket and issue the session")
            .RequireRateLimiting("auth")
            .AllowAnonymous();

        return endpoints;
    }

    private static string RedirectUri(HttpContext http, IConfiguration configuration, string? origin)
    {
        if (configuration["Auth:Oidc:RedirectBase"] is { Length: > 0 } configured)
        {
            return $"{configured.TrimEnd('/')}/api/v1/auth/oidc/callback";
        }

        // The preview proxy speaks TLS to the API while the browser is on HTTP; the SPA sends the
        // origin it is actually on, and only the same host is accepted.
        if (Uri.TryCreate(origin, UriKind.Absolute, out var requested)
            && (requested.Scheme == Uri.UriSchemeHttp || requested.Scheme == Uri.UriSchemeHttps)
            && string.Equals(requested.Host, http.Request.Host.Host, StringComparison.OrdinalIgnoreCase))
        {
            return $"{requested.Scheme}://{requested.Authority}/api/v1/auth/oidc/callback";
        }

        return $"{http.Request.Scheme}://{http.Request.Host}/api/v1/auth/oidc/callback";
    }
}
