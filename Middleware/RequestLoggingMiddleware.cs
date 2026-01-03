using System.Diagnostics;

namespace DevApi.Middleware;

/// <summary>
/// Middleware for logging HTTP requests and responses.
/// Provides comprehensive request/response logging for debugging and monitoring.
/// </summary>
public class RequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLoggingMiddleware> _logger;

    // Paths to exclude from logging (high-frequency or sensitive)
    private static readonly string[] ExcludedPaths = new[]
    {
        "/api/health",
        "/hubs/",
        "/swagger"
    };

    public RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? "";

        // Skip excluded paths
        if (ExcludedPaths.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            await _next(context);
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var requestId = context.TraceIdentifier;
        var method = context.Request.Method;
        var userId = context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

        // Log request
        _logger.LogInformation(
            "HTTP {Method} {Path} started | RequestId: {RequestId} | User: {UserId}",
            method, path, requestId, userId ?? "anonymous");

        try
        {
            await _next(context);

            stopwatch.Stop();

            // Log response
            var statusCode = context.Response.StatusCode;
            var level = statusCode >= 500 ? LogLevel.Error :
                        statusCode >= 400 ? LogLevel.Warning : LogLevel.Information;

            _logger.Log(level,
                "HTTP {Method} {Path} completed {StatusCode} in {ElapsedMs}ms | RequestId: {RequestId}",
                method, path, statusCode, stopwatch.ElapsedMilliseconds, requestId);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex,
                "HTTP {Method} {Path} failed after {ElapsedMs}ms | RequestId: {RequestId}",
                method, path, stopwatch.ElapsedMilliseconds, requestId);
            throw;
        }
    }
}

/// <summary>
/// Extension method for adding request logging middleware
/// </summary>
public static class RequestLoggingMiddlewareExtensions
{
    public static IApplicationBuilder UseRequestLogging(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<RequestLoggingMiddleware>();
    }
}
