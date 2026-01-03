using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using DevApi.Data;
using DevApi.Models;

namespace DevApi.Services.Security;

/// <summary>
/// Service for logging security-relevant audit events.
/// Provides comprehensive audit trail for compliance and security monitoring.
/// </summary>
public interface IAuditLogService
{
    /// <summary>Log a security event</summary>
    Task LogEventAsync(AuditLog entry);

    /// <summary>Log authentication event</summary>
    Task LogAuthEventAsync(string action, string? userId, string? adminId, string? email, bool success,
        string? appId = null, string? ipAddress = null, string? userAgent = null, string? details = null);

    /// <summary>Log data access event</summary>
    Task LogAccessEventAsync(string action, string? userId, string? adminId, string entityType, string entityId,
        string? appId = null, string? ipAddress = null, string? details = null);

    /// <summary>Log data modification event</summary>
    Task LogModificationAsync(string action, string? userId, string? adminId, string entityType, string entityId,
        object? changes = null, string? appId = null, string? ipAddress = null);

    /// <summary>Get audit logs with filtering</summary>
    Task<List<AuditLog>> GetLogsAsync(
        string? appId = null,
        string? action = null,
        string? userId = null,
        string? entityType = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int limit = 100);
}

public class AuditLogService : IAuditLogService
{
    private readonly AppDbContext _db;
    private readonly ILogger<AuditLogService> _logger;

    public AuditLogService(AppDbContext db, ILogger<AuditLogService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task LogEventAsync(AuditLog entry)
    {
        try
        {
            _db.AuditLogs.Add(entry);
            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // Log to file as fallback if DB write fails
            _logger.LogError(ex, "Failed to write audit log: {Action} UserId={UserId} AdminId={AdminId}",
                entry.Action, entry.UserId, entry.AdminId);
        }
    }

    public async Task LogAuthEventAsync(string action, string? userId, string? adminId, string? email, bool success,
        string? appId = null, string? ipAddress = null, string? userAgent = null, string? details = null)
    {
        var entry = new AuditLog
        {
            AppId = appId,
            UserId = userId,
            AdminId = adminId,
            Action = action,
            EntityType = "Authentication",
            Details = JsonSerializer.Serialize(new { email, success, details }),
            IpAddress = ipAddress,
            UserAgent = userAgent
        };

        await LogEventAsync(entry);

        // Also log to structured logging
        if (success)
        {
            _logger.LogInformation("Auth: {Action} for {Email} from {IP}", action, email, ipAddress);
        }
        else
        {
            _logger.LogWarning("Auth FAILED: {Action} for {Email} from {IP} - {Details}",
                action, email, ipAddress, details);
        }
    }

    public async Task LogAccessEventAsync(string action, string? userId, string? adminId, string entityType, string entityId,
        string? appId = null, string? ipAddress = null, string? details = null)
    {
        var entry = new AuditLog
        {
            AppId = appId,
            UserId = userId,
            AdminId = adminId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details,
            IpAddress = ipAddress
        };

        await LogEventAsync(entry);
    }

    public async Task LogModificationAsync(string action, string? userId, string? adminId, string entityType, string entityId,
        object? changes = null, string? appId = null, string? ipAddress = null)
    {
        var entry = new AuditLog
        {
            AppId = appId,
            UserId = userId,
            AdminId = adminId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = changes != null ? JsonSerializer.Serialize(changes) : null,
            IpAddress = ipAddress
        };

        await LogEventAsync(entry);

        _logger.LogInformation("Modification: {Action} on {EntityType}/{EntityId} by User={UserId} Admin={AdminId}",
            action, entityType, entityId, userId, adminId);
    }

    public async Task<List<AuditLog>> GetLogsAsync(
        string? appId = null,
        string? action = null,
        string? userId = null,
        string? entityType = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int limit = 100)
    {
        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrEmpty(appId))
            query = query.Where(l => l.AppId == appId);

        if (!string.IsNullOrEmpty(action))
            query = query.Where(l => l.Action == action);

        if (!string.IsNullOrEmpty(userId))
            query = query.Where(l => l.UserId == userId);

        if (!string.IsNullOrEmpty(entityType))
            query = query.Where(l => l.EntityType == entityType);

        if (fromDate.HasValue)
            query = query.Where(l => l.Timestamp >= fromDate.Value);

        if (toDate.HasValue)
            query = query.Where(l => l.Timestamp <= toDate.Value);

        return await query
            .OrderByDescending(l => l.Timestamp)
            .Take(limit)
            .ToListAsync();
    }
}
