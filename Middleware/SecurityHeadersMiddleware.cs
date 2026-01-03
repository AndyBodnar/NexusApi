namespace DevApi.Middleware;

/// <summary>
/// Middleware to add security headers to all responses.
/// Protects against XSS, clickjacking, MIME sniffing, and other attacks.
/// </summary>
public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IHostEnvironment _env;

    public SecurityHeadersMiddleware(RequestDelegate next, IHostEnvironment env)
    {
        _next = next;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;

        // Prevent MIME type sniffing
        headers["X-Content-Type-Options"] = "nosniff";

        // Prevent clickjacking - deny framing entirely
        headers["X-Frame-Options"] = "DENY";

        // XSS protection for legacy browsers
        headers["X-XSS-Protection"] = "1; mode=block";

        // Referrer policy - send origin only for cross-origin requests
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

        // Permissions policy - restrict access to sensitive browser features
        headers["Permissions-Policy"] = "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), payment=(), usb=()";

        // Content Security Policy
        // In production, be more restrictive; in development, allow eval for hot reload
        if (_env.IsProduction())
        {
            headers["Content-Security-Policy"] =
                "default-src 'self'; " +
                "script-src 'self'; " +
                "style-src 'self' 'unsafe-inline'; " +
                "img-src 'self' data: https:; " +
                "font-src 'self'; " +
                "connect-src 'self'; " +
                "frame-ancestors 'none'; " +
                "base-uri 'self'; " +
                "form-action 'self'";

            // HSTS - only in production with HTTPS
            // max-age=1 year, include subdomains, allow preload
            headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains; preload";
        }
        else
        {
            // Development CSP - more permissive for dev tools
            headers["Content-Security-Policy"] =
                "default-src 'self'; " +
                "script-src 'self' 'unsafe-inline' 'unsafe-eval'; " +
                "style-src 'self' 'unsafe-inline'; " +
                "img-src 'self' data: https:; " +
                "font-src 'self'; " +
                "connect-src 'self' ws: wss:; " +
                "frame-ancestors 'none'";
        }

        // Prevent caching of sensitive responses
        if (context.Request.Path.StartsWithSegments("/api/auth") ||
            context.Request.Path.StartsWithSegments("/api/users"))
        {
            headers["Cache-Control"] = "no-store, no-cache, must-revalidate, proxy-revalidate";
            headers["Pragma"] = "no-cache";
            headers["Expires"] = "0";
        }

        await _next(context);
    }
}

/// <summary>
/// Extension method for adding security headers middleware to the pipeline
/// </summary>
public static class SecurityHeadersMiddlewareExtensions
{
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<SecurityHeadersMiddleware>();
    }
}
