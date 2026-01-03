namespace DevApi.Middleware;

/// <summary>
/// Middleware to validate Content-Type headers on API requests.
/// Ensures that POST/PUT/PATCH requests include proper Content-Type header.
/// </summary>
public class ContentTypeValidationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ContentTypeValidationMiddleware> _logger;

    private static readonly string[] MethodsRequiringBody = { "POST", "PUT", "PATCH" };
    private static readonly string[] AllowedContentTypes = { "application/json", "multipart/form-data" };

    // Paths that don't require content-type validation
    private static readonly string[] ExemptPaths = new[]
    {
        "/api/health",
        "/hubs/"
    };

    public ContentTypeValidationMiddleware(RequestDelegate next, ILogger<ContentTypeValidationMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? "";
        var method = context.Request.Method;

        // Skip validation for exempt paths
        if (IsExemptPath(path))
        {
            await _next(context);
            return;
        }

        // Check if this method requires a body
        if (MethodsRequiringBody.Contains(method, StringComparer.OrdinalIgnoreCase))
        {
            // Skip if no body
            if (context.Request.ContentLength == 0 || context.Request.ContentLength == null)
            {
                await _next(context);
                return;
            }

            var contentType = context.Request.ContentType;

            // Require Content-Type header
            if (string.IsNullOrEmpty(contentType))
            {
                _logger.LogWarning("Missing Content-Type header for {Method} {Path}", method, path);
                context.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync("{\"error\":\"Content-Type header is required\"}");
                return;
            }

            // Validate Content-Type is allowed
            var baseContentType = contentType.Split(';')[0].Trim().ToLowerInvariant();
            if (!AllowedContentTypes.Contains(baseContentType))
            {
                _logger.LogWarning("Unsupported Content-Type '{ContentType}' for {Method} {Path}",
                    contentType, method, path);
                context.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync("{\"error\":\"Unsupported Content-Type. Use application/json or multipart/form-data\"}");
                return;
            }
        }

        await _next(context);
    }

    private static bool IsExemptPath(string path)
    {
        return ExemptPaths.Any(exemptPath =>
            path.StartsWith(exemptPath, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Extension method for adding content-type validation middleware
/// </summary>
public static class ContentTypeValidationMiddlewareExtensions
{
    public static IApplicationBuilder UseContentTypeValidation(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<ContentTypeValidationMiddleware>();
    }
}
