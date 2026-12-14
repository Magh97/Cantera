namespace Cantera.Api.Security;

/// <summary>
/// The refresh token lives in an HttpOnly, SameSite=Strict cookie scoped to the auth routes, so a
/// script cannot read it and a cross-site page cannot send it. The access token stays in memory in
/// the SPA. The cookie is the only place the refresh token travels; no response body carries it.
/// </summary>
public static class RefreshCookie
{
    public const string Name = "cantera_refresh";

    /// <summary>A non-secret flag the SPA can read, so an anonymous visit skips the refresh call.</summary>
    public const string Marker = "cantera_auth";

    private const string Path = "/api/v1/auth";

    private static CookieOptions Options(HttpContext http) => new()
    {
        HttpOnly = true,
        Secure = http.Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        IsEssential = true,
        MaxAge = TimeSpan.FromDays(30),
    };

    public static void Write(HttpContext http, string token)
    {
        http.Response.Cookies.Append(Name, token, Options(http));
        http.Response.Cookies.Append(Marker, "1", new CookieOptions
        {
            HttpOnly = false,
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
            MaxAge = TimeSpan.FromDays(30),
        });
    }

    public static void Clear(HttpContext http)
    {
        http.Response.Cookies.Delete(Name, Options(http));
        http.Response.Cookies.Delete(Marker, new CookieOptions
        {
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/",
        });
    }

    public static string? Read(HttpContext http) =>
        http.Request.Cookies.TryGetValue(Name, out var token) && !string.IsNullOrWhiteSpace(token)
            ? token
            : null;

    /// <summary>
    /// A browser sends Origin on a POST; a mismatch is a cross-site attempt. A request without the
    /// header is a non-browser client (tests, curl) and is allowed, because it cannot ride a cookie.
    /// The host and scheme are the effective ones: UseForwardedHeaders has already replaced them
    /// with X-Forwarded-Host and X-Forwarded-Proto when the proxy is trusted.
    /// </summary>
    public static bool SameOrigin(HttpContext http)
    {
        var origin = http.Request.Headers.Origin.ToString();

        if (string.IsNullOrEmpty(origin))
        {
            return true;
        }

        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var expectedPort = http.Request.Host.Port ?? (http.Request.IsHttps ? 443 : 80);

        return string.Equals(uri.Host, http.Request.Host.Host, StringComparison.OrdinalIgnoreCase)
            && uri.Port == expectedPort;
    }
}
