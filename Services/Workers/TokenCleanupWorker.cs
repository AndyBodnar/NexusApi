using Microsoft.EntityFrameworkCore;
using DevApi.Data;

namespace DevApi.Services.Workers;

/// <summary>
/// Background worker that periodically cleans up expired tokens and password reset requests.
/// Runs hourly to prevent database bloat from expired security tokens.
/// </summary>
public class TokenCleanupWorker : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<TokenCleanupWorker> _logger;

    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    public TokenCleanupWorker(IServiceProvider services, ILogger<TokenCleanupWorker> logger)
    {
        _services = services;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Token Cleanup Worker started");

        // Initial delay to let the app start up
        await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CleanupExpiredTokensAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in Token Cleanup Worker");
            }

            await Task.Delay(CleanupInterval, stoppingToken);
        }

        _logger.LogInformation("Token Cleanup Worker stopped");
    }

    private async Task CleanupExpiredTokensAsync(CancellationToken stoppingToken)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var now = DateTime.UtcNow;

        // Clean up expired blacklisted tokens
        var expiredBlacklistCount = await db.TokenBlacklist
            .Where(t => t.ExpiresAt < now)
            .ExecuteDeleteAsync(stoppingToken);

        if (expiredBlacklistCount > 0)
        {
            _logger.LogInformation("Cleaned up {Count} expired blacklisted tokens", expiredBlacklistCount);
        }

        // Clean up expired/used password reset tokens (older than 24 hours)
        var expiredResetCount = await db.PasswordResets
            .Where(r => r.ExpiresAt < now || (r.IsUsed && r.UsedAt < now.AddHours(-24)))
            .ExecuteDeleteAsync(stoppingToken);

        if (expiredResetCount > 0)
        {
            _logger.LogInformation("Cleaned up {Count} expired password reset tokens", expiredResetCount);
        }

        // Clean up old audit logs (older than 90 days)
        var oldAuditCutoff = now.AddDays(-90);
        var oldAuditCount = await db.AuditLogs
            .Where(a => a.Timestamp < oldAuditCutoff)
            .ExecuteDeleteAsync(stoppingToken);

        if (oldAuditCount > 0)
        {
            _logger.LogInformation("Cleaned up {Count} old audit log entries (>90 days)", oldAuditCount);
        }
    }
}
