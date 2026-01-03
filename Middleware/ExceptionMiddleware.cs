using System.Net;
using System.Text.Json;

namespace DevApi.Middleware;

/// <summary>
/// Global exception handling middleware.
/// Catches all unhandled exceptions and returns consistent error responses.
/// </summary>
public class ExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public ExceptionMiddleware(
        RequestDelegate next,
        ILogger<ExceptionMiddleware> logger,
        IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        var (statusCode, errorCode, message) = MapException(exception);

        // Log with appropriate level
        LogException(exception, errorCode, context);

        // Don't overwrite if response has already started
        if (context.Response.HasStarted)
        {
            _logger.LogWarning("Response already started, cannot write error response");
            return;
        }

        context.Response.ContentType = "application/json";
        context.Response.StatusCode = (int)statusCode;

        var response = new ErrorResponse
        {
            Success = false,
            Error = new ErrorDetail
            {
                Code = errorCode,
                Message = message,
                TraceId = context.TraceIdentifier,
                Details = _env.IsDevelopment() ? exception.ToString() : null
            }
        };

        var jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = _env.IsDevelopment()
        };

        var json = JsonSerializer.Serialize(response, jsonOptions);
        await context.Response.WriteAsync(json);
    }

    private (HttpStatusCode StatusCode, string ErrorCode, string Message) MapException(Exception exception)
    {
        // SECURITY: Only expose detailed messages in development
        var isDev = _env.IsDevelopment();

        return exception switch
        {
            // Auth errors
            UnauthorizedAccessException => (HttpStatusCode.Unauthorized, "UNAUTHORIZED", "Access denied"),

            // Not found errors
            KeyNotFoundException => (HttpStatusCode.NotFound, "NOT_FOUND", "Resource not found"),
            FileNotFoundException => (HttpStatusCode.NotFound, "FILE_NOT_FOUND", "File not found"),

            // Validation/Bad request errors - don't leak exception details in production
            ArgumentNullException e => (HttpStatusCode.BadRequest, "ARGUMENT_NULL",
                isDev ? $"Required argument missing: {e.ParamName}" : "Required argument missing"),
            ArgumentException e => (HttpStatusCode.BadRequest, "BAD_REQUEST",
                isDev ? e.Message : "Invalid request parameters"),
            InvalidOperationException e => (HttpStatusCode.BadRequest, "INVALID_OPERATION",
                isDev ? e.Message : "Invalid operation"),
            FormatException => (HttpStatusCode.BadRequest, "INVALID_FORMAT", "Invalid data format"),

            // Conflict errors
            InvalidDataException => (HttpStatusCode.Conflict, "DATA_CONFLICT", "Data conflict detected"),

            // Timeout errors
            TimeoutException => (HttpStatusCode.GatewayTimeout, "TIMEOUT", "The operation timed out"),
            TaskCanceledException => (HttpStatusCode.GatewayTimeout, "CANCELLED", "The operation was cancelled"),
            OperationCanceledException => (HttpStatusCode.BadRequest, "CANCELLED", "The operation was cancelled"),

            // Database errors - never expose internal DB details
            Microsoft.EntityFrameworkCore.DbUpdateException e =>
                (HttpStatusCode.Conflict, "DATABASE_ERROR", GetDbErrorMessage(e)),

            // HTTP request errors (external API calls)
            HttpRequestException => (HttpStatusCode.BadGateway, "EXTERNAL_ERROR", "External service error"),

            // Default - never expose internal errors
            _ => (HttpStatusCode.InternalServerError, "INTERNAL_ERROR", "An unexpected error occurred")
        };
    }

    private static string GetDbErrorMessage(Microsoft.EntityFrameworkCore.DbUpdateException ex)
    {
        var innerMessage = ex.InnerException?.Message ?? ex.Message;

        if (innerMessage.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase))
        {
            return "A record with this value already exists";
        }

        if (innerMessage.Contains("FOREIGN KEY constraint", StringComparison.OrdinalIgnoreCase))
        {
            return "Invalid reference to related data";
        }

        return "Database operation failed";
    }

    private void LogException(Exception exception, string errorCode, HttpContext context)
    {
        var path = context.Request.Path;
        var method = context.Request.Method;
        var traceId = context.TraceIdentifier;

        // Log critical errors with full stack trace
        if (errorCode == "INTERNAL_ERROR")
        {
            _logger.LogError(exception,
                "Unhandled exception [{ErrorCode}]: {Message} | {Method} {Path} | TraceId: {TraceId}",
                errorCode, exception.Message, method, path, traceId);
        }
        else
        {
            // Log expected errors at warning level
            _logger.LogWarning(
                "Request error [{ErrorCode}]: {Message} | {Method} {Path} | TraceId: {TraceId}",
                errorCode, exception.Message, method, path, traceId);
        }
    }
}

/// <summary>
/// Standardized error response structure
/// </summary>
public class ErrorResponse
{
    public bool Success { get; set; }
    public ErrorDetail Error { get; set; } = new();
}

/// <summary>
/// Error detail structure with optional debug information
/// </summary>
public class ErrorDetail
{
    public string Code { get; set; } = "";
    public string Message { get; set; } = "";
    public string? TraceId { get; set; }
    public string? Details { get; set; }
}

/// <summary>
/// Extension method for adding exception middleware to the pipeline
/// </summary>
public static class ExceptionMiddlewareExtensions
{
    public static IApplicationBuilder UseExceptionMiddleware(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<ExceptionMiddleware>();
    }
}
