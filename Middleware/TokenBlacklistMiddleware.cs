using DevApi.Services;

namespace DevApi.Middleware;

/// <summary>
/// Middleware to check if the JWT token has been blacklisted (e.g., after logout).
/// This ensures tokens can't be reused after logout even if they haven't expired.
/// </summary>
public class TokenBlacklistMiddleware
{
    private readonly RequestDelegate _next;

    public TokenBlacklistMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ITokenService tokenService)
    {
        // Only check for authenticated requests
        if (context.User.Identity?.IsAuthenticated == true)
        {
            // Get the token from cookie or Authorization header
            var token = context.Request.Cookies["access_token"];

            if (string.IsNullOrEmpty(token))
            {
                var authHeader = context.Request.Headers.Authorization.ToString();
                if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer "))
                {
                    token = authHeader["Bearer ".Length..];
                }
            }

            // Check for query string token (SignalR)
            if (string.IsNullOrEmpty(token))
            {
                var path = context.Request.Path;
                if (path.StartsWithSegments("/hubs"))
                {
                    token = context.Request.Query["access_token"];
                }
            }

            // If we have a token, check if it's blacklisted
            if (!string.IsNullOrEmpty(token))
            {
                if (await tokenService.IsTokenBlacklistedAsync(token))
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await context.Response.WriteAsJsonAsync(new { error = "Token has been revoked" });
                    return;
                }
            }
        }

        await _next(context);
    }
}

/// <summary>
/// Extension method for adding token blacklist middleware to the pipeline
/// </summary>
public static class TokenBlacklistMiddlewareExtensions
{
    public static IApplicationBuilder UseTokenBlacklist(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<TokenBlacklistMiddleware>();
    }
}
