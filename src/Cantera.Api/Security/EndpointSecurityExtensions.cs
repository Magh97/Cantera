namespace Cantera.Api.Security;

/// <summary>Endpoint metadata: the roles that may call it. Any one of them is enough.</summary>
public sealed record RoleRequirement(IReadOnlyList<string> Roles);

/// <summary>
/// Endpoint metadata: any signed-in account may call it. Separate from <see cref="RoleRequirement"/>
/// because a user with no role still has to read <c>GET /auth/me</c> to learn that (RN-04).
/// </summary>
public sealed record SignedInOnly;

/// <summary>V2-013. Endpoint metadata: the caller carries a candidate portal token, never an account.</summary>
public sealed record PortalSessionOnly;

public static class EndpointSecurityExtensions
{
    /// <summary>
    /// Declares the roles an endpoint accepts. This is the only guard mechanism: the
    /// inventory test fails when an endpoint carries neither this nor <see cref="RequireSignedIn"/>,
    /// which is what stops a route from shipping unprotected (IAM-05).
    /// </summary>
    public static TBuilder RequireRoles<TBuilder>(this TBuilder builder, params string[] roles)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new RoleRequirement(roles));
        return builder;
    }

    public static TBuilder RequireSignedIn<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new SignedInOnly());
        return builder;
    }

    /// <summary>V2-013. The endpoint accepts only a candidate portal token, resolved by its own guard.</summary>
    public static TBuilder RequirePortalSession<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new PortalSessionOnly());
        return builder;
    }

    /// <summary>IAM-09: the enrollment ticket is a session only here, never on another route.</summary>
    public static TBuilder AllowMfaEnrollment<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new AllowMfaEnrollmentAttribute());
        return builder;
    }

    /// <summary>S-08: reachable while the account still carries a temporary password.</summary>
    public static TBuilder AllowPasswordChange<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new AllowPasswordChangeAttribute());
        return builder;
    }
}
