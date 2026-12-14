using Cantera.Api.Errors;
using Cantera.Application.Abstractions;
using Cantera.Application.Errors;
using Cantera.Application.Mfa;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Microsoft.AspNetCore.Authorization;

namespace Cantera.Api.Security;

/// <summary>
/// The single door every API endpoint passes through. It answers three questions in order:
/// is this endpoint guarded at all, is the caller signed in, and does the caller hold one of
/// the declared roles. Roles are read from the database on every request, because IAM-04
/// says removing a role has to take effect on the next request, not when the token expires.
/// </summary>
public sealed class RoleGuardFilter(
    CurrentSession session,
    IIdentityDirectory directory,
    ITenantResolver tenantResolver,
    ITenantContext tenantContext,
    ITenantBinder tenantBinder,
    ILogger<RoleGuardFilter> logger) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var endpoint = http.GetEndpoint();

        if (endpoint?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            return await next(context);
        }

        var requirement = endpoint?.Metadata.GetMetadata<RoleRequirement>();
        var signedInOnly = endpoint?.Metadata.GetMetadata<SignedInOnly>();

        if (requirement is null && signedInOnly is null)
        {
            logger.LogError(
                "Endpoint {Endpoint} declares no guard. The inventory test should have failed the build.",
                endpoint?.DisplayName ?? http.Request.Path);
            return Results.Json(
                ApiError.Of(http, ErrorCodes.Unauthorized, "This endpoint declares no access rule."),
                statusCode: StatusCodes.Status500InternalServerError);
        }

        if (http.User.Identity?.IsAuthenticated != true)
        {
            return Refusal(http, ErrorCodes.Unauthorized, "Authentication is required.");
        }

        if (!Guid.TryParse(http.User.FindFirst("sub")?.Value, out var userId) ||
            !Guid.TryParse(http.User.FindFirst("tenant_id")?.Value, out var tenantId))
        {
            return Refusal(http, ErrorCodes.Unauthorized, "The token does not identify an account.");
        }

        var familyId = Guid.TryParse(http.User.FindFirst("sid")?.Value, out var parsedFamily)
            ? parsedFamily
            : (Guid?)null;

        var user = await directory.FindSessionUserAsync(
            userId, tenantId, http.RequestAborted, familyId);

        if (user is null || !user.Active)
        {
            return Refusal(http, ErrorCodes.Unauthorized, "The account is not active.");
        }

        // TEN-07. A token is for a tenant, and the host says which tenant this request serves:
        // a session from another tenant is not a session here.
        var hostTenant = await tenantResolver.ResolveAsync(tenantContext.Host, http.RequestAborted);

        if (hostTenant is null)
        {
            return Refusal(http, ErrorCodes.TenantNotFound, "This host is not configured for a tenant.");
        }

        if (hostTenant.Id != user.TenantId)
        {
            return Refusal(http, ErrorCodes.Unauthorized, "This session belongs to another tenant.");
        }

        session.User = user;
        tenantBinder.Bind(user.TenantId);

        // IAM-09. The enrollment and challenge tickets are signed by the same key as a session, so
        // the scope claim is what keeps them from being one: an enrollment ticket may only reach
        // the two enrollment actions, and a challenge is used in the verify body, never as a bearer.
        if (http.User.FindFirst("scope")?.Value is { Length: > 0 } scope)
        {
            if (scope == MfaScopes.Enrollment
                && endpoint?.Metadata.GetMetadata<AllowMfaEnrollmentAttribute>() is not null)
            {
                // The enrollment ticket may reach the two actions that give it a purpose.
            }
            else if (scope == MfaScopes.Enrollment)
            {
                return Refusal(http, ErrorCodes.MfaEnrollmentRequired, "Enroll a second factor before using the system.");
            }
            else
            {
                return Refusal(http, ErrorCodes.Unauthorized, "This ticket is not a session.");
            }
        }

        // S-08. A temporary password is a credential the administrator knows: it buys the
        // profile, the password change and the way out, not the business routes.
        if (user.MustChangePassword
            && endpoint?.Metadata.GetMetadata<AllowPasswordChangeAttribute>() is null)
        {
            return Refusal(
                http,
                ErrorCodes.PasswordChangeRequired,
                "The password must be changed before using the system.");
        }

        if (requirement is not null && !requirement.Roles.Any(user.Roles.Contains))
        {
            return Refusal(http, ErrorCodes.Forbidden, "The account does not hold a required role.");
        }

        return await next(context);
    }

    private static IResult Refusal(HttpContext http, string code, string message) =>
        Results.Json(ApiError.Of(http, code, message), statusCode: ErrorCatalog.StatusFor(code));
}

