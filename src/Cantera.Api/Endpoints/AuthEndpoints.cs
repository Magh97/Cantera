using Cantera.Application.Iam.Login;

namespace Cantera.Api.Endpoints;

/// <summary>
/// IAM-01. The response carries the pair and nothing else: the profile has its own
/// operation, so the sign-in contract does not grow a second source of truth.
/// </summary>
public static class AuthEndpoints
{
    private sealed record LoginRequest(string? Email, string? Password);

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/auth").WithTags("Auth");

        group.MapPost("/login", async (LoginRequest request, LoginHandler handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.HandleAsync(new LoginCommand(request.Email, request.Password), cancellationToken);

                return Results.Ok(new
                {
                    accessToken = result.AccessToken,
                    refreshToken = result.RefreshToken,
                    expiresIn = result.ExpiresIn,
                });
            })
            .WithName("auth.login")
            .WithSummary("Sign in with email and password")
            .AllowAnonymous();

        return endpoints;
    }
}
