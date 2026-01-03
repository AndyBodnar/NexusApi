using System.Text.RegularExpressions;

namespace DevApi.Middleware;

/// <summary>
/// Middleware that sanitizes sensitive data from requests/logs.
/// Ensures tokens and credentials are not exposed in logs.
/// </summary>
public partial class RequestSanitizationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestSanitizationMiddleware> _logger;

    // Patterns for sensitive data
    [GeneratedRegex(@"access_token=[^&\s]*", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex AccessTokenPattern();

    [GeneratedRegex(@"Bearer\s+[^\s]+", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex BearerTokenPattern();

    [GeneratedRegex(@"[""']?password[""']?\s*[:=]\s*[""']?[^""',}\s]+[""']?", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex PasswordPattern();

    [GeneratedRegex(@"[""']?api[_-]?key[""']?\s*[:=]\s*[""']?[^""',}\s]+[""']?", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex ApiKeyPattern();

    public RequestSanitizationMiddleware(RequestDelegate next, ILogger<RequestSanitizationMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Store original query string for internal processing
        var originalQueryString = context.Request.QueryString.Value;

        // Create sanitized version for any logging that might occur
        if (!string.IsNullOrEmpty(originalQueryString))
        {
            var sanitized = SanitizeQueryString(originalQueryString);
            context.Items["SanitizedQueryString"] = sanitized;
        }

        await _next(context);
    }

    /// <summary>
    /// Sanitizes query string by removing sensitive parameters
    /// </summary>
    public static string SanitizeQueryString(string queryString)
    {
        var result = AccessTokenPattern().Replace(queryString, "access_token=[REDACTED]");
        return result;
    }

    /// <summary>
    /// Sanitizes any string for logging purposes
    /// </summary>
    public static string SanitizeForLogging(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;

        var result = input;
        result = AccessTokenPattern().Replace(result, "access_token=[REDACTED]");
        result = BearerTokenPattern().Replace(result, "Bearer [REDACTED]");
        result = PasswordPattern().Replace(result, "password=[REDACTED]");
        result = ApiKeyPattern().Replace(result, "api_key=[REDACTED]");

        return result;
    }
}

/// <summary>
/// Extension method for adding sanitization middleware
/// </summary>
public static class RequestSanitizationMiddlewareExtensions
{
    public static IApplicationBuilder UseRequestSanitization(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<RequestSanitizationMiddleware>();
    }
}
