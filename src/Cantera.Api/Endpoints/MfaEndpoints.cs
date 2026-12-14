using Cantera.Api.Security;
using Cantera.Application.Abstractions;
using Cantera.Application.Iam;
using Cantera.Application.Mfa;

namespace Cantera.Api.Endpoints;

/// <summary>
/// IAM-09. Enrollment and confirmation are the only two actions an enrollment ticket may call;
/// verification takes the challenge in the body because a challenge is not a session either.
/// </summary>
public static class MfaEndpoints
{
    private sealed record ConfirmRequest(string? Secret, string? Code);

    private sealed record VerifyRequest(string? Challenge, string? Code);

    public static IEndpointRouteBuilder MapMfaEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/auth/mfa").WithTags("Auth");

        group.MapPost("/enroll", async (
                CurrentSession session,
                EnrollMfaHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(session.Require().Id, cancellationToken)))
            .WithName("auth.mfa.enroll")
            .WithSummary("Start MFA enrollment; returns the secret and the otpauth URI")
            .RequireSignedIn()
            .AllowMfaEnrollment()
            .AllowPasswordChange();

        group.MapPost("/confirm", async (
                ConfirmRequest request,
                CurrentSession session,
                ConfirmMfaHandler handler,
                CancellationToken cancellationToken) =>
                Results.Ok(await handler.HandleAsync(
                    session.Require().Id, request.Secret, request.Code, cancellationToken)))
            .WithName("auth.mfa.confirm")
            .WithSummary("Confirm the factor with a code and store the secret encrypted")
            .RequireSignedIn()
            .AllowMfaEnrollment()
            .AllowPasswordChange();

        group.MapPost("/verify", async (
                HttpContext http,
                VerifyRequest request,
                VerifyMfaHandler handler,
                CancellationToken cancellationToken) =>
            {
                var pair = await handler.HandleAsync(request.Challenge, request.Code, cancellationToken);
                RefreshCookie.Write(http, pair.RefreshToken);

                return Results.Ok(new
                {
                    accessToken = pair.AccessToken,
                    expiresIn = pair.ExpiresIn,
                });
            })
            .WithName("auth.mfa.verify")
            .WithSummary("Verify the code behind a challenge and issue the session")
            .RequireRateLimiting("auth")
            .AllowAnonymous();

        return endpoints;
    }
}
