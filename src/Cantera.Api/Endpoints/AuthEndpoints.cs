using Cantera.Application.Abstractions;
using Cantera.Application.Iam;
using Cantera.Application.Iam.Invitations;
using Cantera.Application.Iam.Login;
using Cantera.Application.Iam.Logout;
using Cantera.Application.Iam.Profile;
using Cantera.Application.Iam.Refresh;
using Cantera.Api.Security;

namespace Cantera.Api.Endpoints;

/// <summary>
/// IAM-01, IAM-07 and the two session operations that need a session: the profile and
/// sign-out. Both answer from the account the guard already resolved, so neither pays for
/// a second lookup.
/// </summary>
public static class AuthEndpoints
{
    private sealed record LoginRequest(string? Email, string? Password, string? Code);

    private sealed record RefreshRequest(string? RefreshToken);

    private sealed record AcceptInvitationRequest(string? Token, string? Password);

    private sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

    private sealed record LoginResponse(
        string? AccessToken,
        int? ExpiresIn,
        bool MfaRequired,
        bool MfaEnrollmentRequired,
        string? MfaChallenge,
        string? MfaEnrollmentToken,
        int? MfaExpiresIn);

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/auth").WithTags("Auth");

        group.MapPost("/login", async (HttpContext http, LoginRequest request, LoginHandler handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.HandleAsync(
                    new LoginCommand(request.Email, request.Password, request.Code), cancellationToken);

                if (result.Session is { } session)
                {
                    RefreshCookie.Write(http, session.RefreshToken);
                }

                return Results.Ok(Body(result));
            })
            .WithName("auth.login")
            .WithSummary("Sign in with email and password; answers a session, a code challenge or an enrollment ticket")
            .RequireRateLimiting("auth")
            .AllowAnonymous();

        group.MapPost("/refresh", async (HttpContext http, RefreshRequest? request, RefreshSessionHandler handler, CancellationToken cancellationToken) =>
            {
                var cookie = RefreshCookie.Read(http);
                var token = cookie ?? request?.RefreshToken;

                if (string.IsNullOrWhiteSpace(token))
                {
                    return Results.Unauthorized();
                }

                // A cookie that arrives from another origin is not a session; a body token cannot be
                // sent cross-site without a CORS preflight, so only the cookie path needs the check.
                if (cookie is not null && !RefreshCookie.SameOrigin(http))
                {
                    return Results.Forbid();
                }

                var pair = await handler.HandleAsync(new RefreshSessionCommand(token), cancellationToken);
                RefreshCookie.Write(http, pair.RefreshToken);

                return Results.Ok(Pair(pair));
            })
            .WithName("auth.refresh")
            .WithSummary("Rotate the refresh token")
            .RequireRateLimiting("auth")
            .AllowAnonymous();

        group.MapPost("/invitations/accept", async (
                HttpContext http,
                AcceptInvitationRequest request,
                AnonymousTenant tenant,
                AcceptInvitationHandler handler,
                CancellationToken cancellationToken) =>
            {
                await tenant.RequireAsync(cancellationToken);
                var pair = await handler.HandleAsync(request.Token, request.Password, cancellationToken);
                RefreshCookie.Write(http, pair.RefreshToken);

                return Results.Ok(new
                {
                    accessToken = pair.AccessToken,
                    expiresIn = pair.ExpiresIn,
                });
            })
            .WithName("auth.invitations.accept")
            .WithSummary("Accept an invitation and choose the password")
            .RequireRateLimiting("auth")
            .AllowAnonymous();

        group.MapGet("/me", (CurrentSession session) =>
            {
                var user = session.Require();

                return Results.Ok(new MeResult(
                    user.Id,
                    user.Email,
                    user.FullName,
                    user.MfaEnabled,
                    user.MustChangePassword,
                    user.Roles.Order(StringComparer.Ordinal).ToArray()));
            })
            .WithName("auth.me")
            .WithSummary("Current user, roles and permissions")
            .RequireSignedIn()
            .AllowPasswordChange();

        group.MapPost("/logout", async (HttpContext http, CurrentSession session, LogoutHandler handler, CancellationToken cancellationToken) =>
            {
                // The family comes from the token itself, so signing out on one device does
                // not have to end the sessions the user has open elsewhere.
                if (Guid.TryParse(http.User.FindFirst("sid")?.Value, out var familyId))
                {
                    await handler.HandleAsync(familyId, cancellationToken);
                }

                RefreshCookie.Clear(http);

                return Results.NoContent();
            })
            .WithName("auth.logout")
            .WithSummary("Revoke the current session family")
            .RequireSignedIn()
            .AllowPasswordChange();

        group.MapPost("/change-password", async (
                HttpContext http,
                CurrentSession session,
                ChangePasswordRequest request,
                ChangePasswordHandler handler,
                CancellationToken cancellationToken) =>
            {
                // S-08. Every other session family is revoked; the answer carries a fresh one so
                // the person who just chose their password keeps working without signing in again.
                var pair = await handler.HandleAsync(
                    session.Require().Id,
                    new ChangePasswordCommand(request.CurrentPassword, request.NewPassword),
                    cancellationToken);
                RefreshCookie.Write(http, pair.RefreshToken);

                return Results.Ok(new
                {
                    accessToken = pair.AccessToken,
                    expiresIn = pair.ExpiresIn,
                });
            })
            .WithName("auth.change-password")
            .WithSummary("Change the password and revoke every other session")
            .RequireRateLimiting("auth")
            .RequireSignedIn()
            .AllowPasswordChange();

        return endpoints;
    }

    private static LoginResponse Body(LoginResult result) => new(
        result.Session?.AccessToken,
        result.Session?.ExpiresIn,
        result.MfaChallenge is not null,
        result.MfaEnrollmentToken is not null,
        result.MfaChallenge,
        result.MfaEnrollmentToken,
        result.MfaExpiresIn);

    private static object Pair(SessionPair pair) => new
    {
        accessToken = pair.AccessToken,
        expiresIn = pair.ExpiresIn,
    };
}
