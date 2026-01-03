using Polly;
using Polly.Retry;

namespace DevApi.Services;

/// <summary>
/// Provides resilience policies for handling transient failures.
/// Uses Polly for retry, circuit breaker, and timeout patterns.
/// </summary>
public static class ResiliencePolicies
{
    /// <summary>
    /// Creates a retry policy for async operations that return a value.
    /// Uses exponential backoff (2^n seconds) between retries.
    /// </summary>
    public static AsyncRetryPolicy<T> GetRetryPolicy<T>(
        int retryCount = 3,
        ILogger? logger = null)
    {
        return Policy<T>
            .Handle<HttpRequestException>()
            .Or<TimeoutException>()
            .Or<TaskCanceledException>(ex => !ex.CancellationToken.IsCancellationRequested)
            .WaitAndRetryAsync(
                retryCount,
                retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)),
                onRetry: (outcome, timespan, retryAttempt, context) =>
                {
                    logger?.LogWarning(
                        "Retry {RetryAttempt}/{MaxRetries} after {Delay}s due to: {Error}",
                        retryAttempt, retryCount, timespan.TotalSeconds,
                        outcome.Exception?.Message ?? "Unknown error");
                });
    }

    /// <summary>
    /// Creates a retry policy for async operations without return value.
    /// Uses exponential backoff (2^n seconds) between retries.
    /// </summary>
    public static AsyncRetryPolicy GetRetryPolicy(
        int retryCount = 3,
        ILogger? logger = null)
    {
        return Policy
            .Handle<HttpRequestException>()
            .Or<TimeoutException>()
            .Or<TaskCanceledException>(ex => !ex.CancellationToken.IsCancellationRequested)
            .WaitAndRetryAsync(
                retryCount,
                retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)),
                onRetry: (exception, timespan, retryAttempt, context) =>
                {
                    logger?.LogWarning(
                        "Retry {RetryAttempt}/{MaxRetries} after {Delay}s due to: {Error}",
                        retryAttempt, retryCount, timespan.TotalSeconds,
                        exception.Message);
                });
    }

    /// <summary>
    /// Creates a retry policy for database operations.
    /// Handles transient database errors with exponential backoff.
    /// </summary>
    public static AsyncRetryPolicy GetDatabaseRetryPolicy(
        int retryCount = 3,
        ILogger? logger = null)
    {
        return Policy
            .Handle<Microsoft.EntityFrameworkCore.DbUpdateException>()
            .Or<TimeoutException>()
            .WaitAndRetryAsync(
                retryCount,
                retryAttempt => TimeSpan.FromMilliseconds(Math.Pow(2, retryAttempt) * 100),
                onRetry: (exception, timespan, retryAttempt, context) =>
                {
                    logger?.LogWarning(
                        "Database retry {RetryAttempt}/{MaxRetries} after {Delay}ms due to: {Error}",
                        retryAttempt, retryCount, timespan.TotalMilliseconds,
                        exception.Message);
                });
    }

    /// <summary>
    /// Creates a retry policy specifically for LLM API calls.
    /// Handles rate limits (429) and server errors (5xx).
    /// </summary>
    public static AsyncRetryPolicy<HttpResponseMessage> GetLlmRetryPolicy(
        int retryCount = 3,
        ILogger? logger = null)
    {
        return Policy<HttpResponseMessage>
            .HandleResult(r => (int)r.StatusCode == 429 || (int)r.StatusCode >= 500)
            .Or<HttpRequestException>()
            .Or<TimeoutException>()
            .WaitAndRetryAsync(
                retryCount,
                retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)),
                onRetry: (outcome, timespan, retryAttempt, context) =>
                {
                    var statusCode = outcome.Result?.StatusCode;
                    var error = outcome.Exception?.Message ?? $"Status: {statusCode}";
                    logger?.LogWarning(
                        "LLM retry {RetryAttempt}/{MaxRetries} after {Delay}s due to: {Error}",
                        retryAttempt, retryCount, timespan.TotalSeconds, error);
                });
    }

    /// <summary>
    /// Creates a retry policy for email sending operations.
    /// Includes longer delays for rate limiting scenarios.
    /// </summary>
    public static AsyncRetryPolicy GetEmailRetryPolicy(
        int retryCount = 3,
        ILogger? logger = null)
    {
        return Policy
            .Handle<HttpRequestException>()
            .Or<TimeoutException>()
            .Or<InvalidOperationException>(ex => ex.Message.Contains("rate", StringComparison.OrdinalIgnoreCase))
            .WaitAndRetryAsync(
                retryCount,
                retryAttempt =>
                {
                    // Longer delays for email to avoid rate limits
                    var delay = TimeSpan.FromSeconds(Math.Pow(3, retryAttempt));
                    return delay > TimeSpan.FromMinutes(2) ? TimeSpan.FromMinutes(2) : delay;
                },
                onRetry: (exception, timespan, retryAttempt, context) =>
                {
                    logger?.LogWarning(
                        "Email retry {RetryAttempt}/{MaxRetries} after {Delay}s due to: {Error}",
                        retryAttempt, retryCount, timespan.TotalSeconds,
                        exception.Message);
                });
    }
}

/// <summary>
/// Extension methods for configuring Polly with HttpClient
/// </summary>
public static class PollyHttpClientExtensions
{
    /// <summary>
    /// Adds Polly retry and timeout policies to an HttpClient
    /// </summary>
    public static IHttpClientBuilder AddResiliencePolicy(
        this IHttpClientBuilder builder,
        int retryCount = 3,
        TimeSpan? timeout = null)
    {
        timeout ??= TimeSpan.FromSeconds(30);

        return builder
            .AddTransientHttpErrorPolicy(policy =>
                policy.WaitAndRetryAsync(
                    retryCount,
                    retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt))))
            .AddPolicyHandler(Policy.TimeoutAsync<HttpResponseMessage>(timeout.Value));
    }
}
