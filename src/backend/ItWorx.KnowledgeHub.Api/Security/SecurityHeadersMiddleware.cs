namespace ItWorx.KnowledgeHub.Api.Security;

/// <summary>Applies the baseline production security headers from
/// docs/12-auth-security.md to every response. HSTS is intentionally left to the
/// reverse proxy, which terminates TLS (see docs/23-deployment-unraid.md).</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;

        headers["X-Content-Type-Options"] = "nosniff";
        headers["Referrer-Policy"] = "same-origin";
        headers["X-Frame-Options"] = "DENY";
        headers["Permissions-Policy"] =
            "camera=(), microphone=(), geolocation=(), interest-cohort=()";
        headers["Content-Security-Policy"] =
            "default-src 'self'; " +
            "script-src 'self'; " +
            "style-src 'self' 'unsafe-inline'; " +
            "img-src 'self' data:; " +
            "font-src 'self'; " +
            "object-src 'none'; " +
            "base-uri 'self'; " +
            "form-action 'self'; " +
            "frame-ancestors 'none'";

        await next(context);
    }
}
