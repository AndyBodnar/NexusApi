using System.Security.Cryptography;

namespace DevApi.Middleware;

/// <summary>
/// CSRF protection middleware using double submit cookie pattern.
/// - Sets a CSRF token in a non-httpOnly cookie (readable by JavaScript)
/// - Validates that state-changing requests include the token in X-CSRF-Token header
/// </summary>
public class CsrfProtectionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<CsrfProtectionMiddleware> _logger;

    private const string CsrfCookieName = "csrf_token";
    private const string CsrfHeaderName = "X-CSRF-Token";
    private const int TokenLengthBytes = 32;

    // Paths that don't require CSRF validation (pre-auth endpoints)
    private static readonly string[] ExemptPaths = new[]
    {
        "/api/auth/hub/login",
        "/api/auth/app/",  // Prefix match for app login/register
        "/api/auth/refresh",
        "/api/health",
        "/hubs/"  // SignalR uses its own auth
    };

    // Methods that modify state and require CSRF validation
    private static readonly string[] StateChangingMethods = new[]
    {
        "POST", "PUT", "DELETE", "PATCH"
    };

    public CsrfProtectionMiddleware(RequestDelegate next, ILogger<CsrfProtectionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? "";
        var method = context.Request.Method;

        // Always ensure CSRF cookie exists for authenticated responses
        EnsureCsrfCookie(context);

        // Check if this is a state-changing request that needs validation
        if (StateChangingMethods.Contains(method, StringComparer.OrdinalIgnoreCase))
        {
            // Skip exempt paths
            if (!IsExemptPath(path))
            {
                // Validate CSRF token
                if (!ValidateCsrfToken(context))
                {
                    _logger.LogWarning("CSRF validation failed for {Method} {Path}", method, path);
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync("{\"error\":\"CSRF token validation failed\"}");
                    return;
                }
            }
        }

        await _next(context);
    }

    private static bool IsExemptPath(string path)
    {
        return ExemptPaths.Any(exemptPath =>
            path.StartsWith(exemptPath, StringComparison.OrdinalIgnoreCase));
    }

    private void EnsureCsrfCookie(HttpContext context)
    {
        // Only set cookie if not already present
        if (!context.Request.Cookies.ContainsKey(CsrfCookieName))
        {
            var token = GenerateCsrfToken();
            var isProduction = context.RequestServices
                .GetRequiredService<IWebHostEnvironment>().IsProduction();

            context.Response.Cookies.Append(CsrfCookieName, token, new CookieOptions
            {
                HttpOnly = false,  // JavaScript must be able to read this
                Secure = isProduction,
                SameSite = isProduction ? SameSiteMode.Strict : SameSiteMode.Lax,
                Path = "/",
                MaxAge = TimeSpan.FromDays(1)
            });
        }
    }

    private bool ValidateCsrfToken(HttpContext context)
    {
        // Get token from cookie
        if (!context.Request.Cookies.TryGetValue(CsrfCookieName, out var cookieToken))
        {
            _logger.LogDebug("CSRF cookie not found");
            return false;
        }

        // Get token from header
        if (!context.Request.Headers.TryGetValue(CsrfHeaderName, out var headerToken))
        {
            _logger.LogDebug("CSRF header not found");
            return false;
        }

        // Compare tokens (constant time comparison to prevent timing attacks)
        var cookieBytes = System.Text.Encoding.UTF8.GetBytes(cookieToken);
        var headerBytes = System.Text.Encoding.UTF8.GetBytes(headerToken.ToString());

        return CryptographicOperations.FixedTimeEquals(cookieBytes, headerBytes);
    }

    private static string GenerateCsrfToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenLengthBytes);
        return Convert.ToBase64String(bytes);
    }
}

/// <summary>
/// Extension method for adding CSRF protection middleware
/// </summary>
public static class CsrfProtectionMiddlewareExtensions
{
    public static IApplicationBuilder UseCsrfProtection(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<CsrfProtectionMiddleware>();
    }
}
