namespace Cantera.Api.Security;

/// <summary>
/// V2-026. The one place that writes the browser perimeter. Both the normal pipeline and the
/// exception handler call it, because the handler clears the response before writing the envelope
/// and an error without the headers is the same policy gap as a page without them.
/// </summary>
public static class SecurityHeaders
{
    public static void Apply(HttpContext context, bool isDevelopment)
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        headers["X-Correlation-ID"] = context.TraceIdentifier;
        // S-13. Styles come only from the bundled stylesheet; the SPA has no inline style attributes
        // (the progress bars are native <progress> elements styled in CSS).
        headers["Content-Security-Policy"] =
            "default-src 'self'; img-src 'self' data:; style-src 'self'; "
            + "font-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; "
            + "form-action 'self'";

        if (context.Request.IsHttps && !isDevelopment)
        {
            headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        }
    }
}
