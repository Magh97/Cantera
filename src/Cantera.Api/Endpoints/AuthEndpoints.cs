using Cantera.Application.Iam;
using Cantera.Application.Iam.Login;
using Cantera.Application.Iam.Refresh;

namespace Cantera.Api.Endpoints;

/// <summary>
/// IAM-01 and IAM-07. Both operations answer with the same shape, because a client that
/// rotates mid-session should not have to learn a second contract to keep going.
/// </summary>
public static class AuthEndpoints
{
    private sealed record LoginRequest(string? Email, string? Password);

    private sealed record RefreshRequest(string? RefreshToken);

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/auth").WithTags("Auth");

        group.MapPost("/login", async (LoginRequest request, LoginHandler handler, CancellationToken cancellationToken) =>
            {
                var pair = await handler.HandleAsync(new LoginCommand(request.Email, request.Password), cancellationToken);

                return Results.Ok(Pair(pair));
            })
            .WithName("auth.login")
            .WithSummary("Sign in with email and password")
            .AllowAnonymous();

        group.MapPost("/refresh", async (RefreshRequest request, RefreshSessionHandler handler, CancellationToken cancellationToken) =>
            {
                var pair = await handler.HandleAsync(new RefreshSessionCommand(request.RefreshToken), cancellationToken);

                return Results.Ok(Pair(pair));
            })
            .WithName("auth.refresh")
            .WithSummary("Rotate the refresh token")
            .AllowAnonymous();

        return endpoints;
    }

    private static object Pair(SessionPair pair) => new
    {
        accessToken = pair.AccessToken,
        refreshToken = pair.RefreshToken,
        expiresIn = pair.ExpiresIn,
    };
}
