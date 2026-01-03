using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text;
using System.Text.Json;
using DevApi.Data;
using DevApi.Models;

namespace DevApi.Controllers;

[ApiController]
[Route("api/audit-logs")]
[Authorize]
public class AuditLogsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<AuditLogsController> _logger;

    public AuditLogsController(AppDbContext db, ILogger<AuditLogsController> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// Get audit logs with filtering
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<AuditLogResponse>> GetLogs(
        [FromQuery] string? appId = null,
        [FromQuery] string? userId = null,
        [FromQuery] string? action = null,
        [FromQuery] string? entityType = null,
        [FromQuery] DateTime? startDate = null,
        [FromQuery] DateTime? endDate = null,
        [FromQuery] int page = 1,
        [FromQuery] int limit = 50)
    {
        var query = _db.AuditLogs.AsQueryable();

        if (!string.IsNullOrEmpty(appId))
        {
            query = query.Where(l => l.AppId == appId);
        }

        if (!string.IsNullOrEmpty(userId))
        {
            query = query.Where(l => l.UserId == userId || l.AdminId == userId);
        }

        if (!string.IsNullOrEmpty(action))
        {
            query = query.Where(l => l.Action.Contains(action));
        }

        if (!string.IsNullOrEmpty(entityType))
        {
            query = query.Where(l => l.EntityType == entityType);
        }

        if (startDate.HasValue)
        {
            query = query.Where(l => l.Timestamp >= startDate.Value);
        }

        if (endDate.HasValue)
        {
            query = query.Where(l => l.Timestamp <= endDate.Value);
        }

        var total = await query.CountAsync();
        var logs = await query
            .AsNoTracking()
            .OrderByDescending(l => l.Timestamp)
            .Skip((page - 1) * limit)
            .Take(limit)
            .ToListAsync();

        return new AuditLogResponse
        {
            Items = logs,
            Total = total,
            Page = page,
            Limit = limit,
            TotalPages = (int)Math.Ceiling((double)total / limit)
        };
    }

    /// <summary>
    /// Get a single audit log by ID
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<AuditLog>> GetLog(string id)
    {
        var log = await _db.AuditLogs.FindAsync(id);
        if (log == null)
        {
            return NotFound(new { error = "Audit log not found" });
        }
        return log;
    }

    /// <summary>
    /// Export audit logs to CSV
    /// </summary>
    [HttpGet("export/csv")]
    public async Task<IActionResult> ExportCsv(
        [FromQuery] string? appId = null,
        [FromQuery] string? userId = null,
        [FromQuery] string? action = null,
        [FromQuery] string? entityType = null,
        [FromQuery] DateTime? startDate = null,
        [FromQuery] DateTime? endDate = null,
        [FromQuery] int limit = 10000)
    {
        var query = _db.AuditLogs.AsQueryable();

        if (!string.IsNullOrEmpty(appId))
        {
            query = query.Where(l => l.AppId == appId);
        }

        if (!string.IsNullOrEmpty(userId))
        {
            query = query.Where(l => l.UserId == userId || l.AdminId == userId);
        }

        if (!string.IsNullOrEmpty(action))
        {
            query = query.Where(l => l.Action.Contains(action));
        }

        if (!string.IsNullOrEmpty(entityType))
        {
            query = query.Where(l => l.EntityType == entityType);
        }

        if (startDate.HasValue)
        {
            query = query.Where(l => l.Timestamp >= startDate.Value);
        }

        if (endDate.HasValue)
        {
            query = query.Where(l => l.Timestamp <= endDate.Value);
        }

        var logs = await query
            .AsNoTracking()
            .OrderByDescending(l => l.Timestamp)
            .Take(limit)
            .ToListAsync();

        var csv = new StringBuilder();
        csv.AppendLine("Id,AppId,UserId,AdminId,Action,EntityType,EntityId,IpAddress,UserAgent,Timestamp,Details");

        foreach (var log in logs)
        {
            var details = log.Details?.Replace("\"", "\"\"") ?? "";
            csv.AppendLine($"\"{log.Id}\",\"{log.AppId}\",\"{log.UserId}\",\"{log.AdminId}\",\"{log.Action}\",\"{log.EntityType}\",\"{log.EntityId}\",\"{log.IpAddress}\",\"{log.UserAgent?.Replace("\"", "\"\"")}\",\"{log.Timestamp:O}\",\"{details}\"");
        }

        var bytes = Encoding.UTF8.GetBytes(csv.ToString());
        var filename = $"audit-logs-{DateTime.UtcNow:yyyy-MM-dd-HHmmss}.csv";

        _logger.LogInformation("Exported {Count} audit logs to CSV", logs.Count);
        return File(bytes, "text/csv", filename);
    }

    /// <summary>
    /// Export audit logs to JSON
    /// </summary>
    [HttpGet("export/json")]
    public async Task<IActionResult> ExportJson(
        [FromQuery] string? appId = null,
        [FromQuery] string? userId = null,
        [FromQuery] string? action = null,
        [FromQuery] string? entityType = null,
        [FromQuery] DateTime? startDate = null,
        [FromQuery] DateTime? endDate = null,
        [FromQuery] int limit = 10000)
    {
        var query = _db.AuditLogs.AsQueryable();

        if (!string.IsNullOrEmpty(appId))
        {
            query = query.Where(l => l.AppId == appId);
        }

        if (!string.IsNullOrEmpty(userId))
        {
            query = query.Where(l => l.UserId == userId || l.AdminId == userId);
        }

        if (!string.IsNullOrEmpty(action))
        {
            query = query.Where(l => l.Action.Contains(action));
        }

        if (!string.IsNullOrEmpty(entityType))
        {
            query = query.Where(l => l.EntityType == entityType);
        }

        if (startDate.HasValue)
        {
            query = query.Where(l => l.Timestamp >= startDate.Value);
        }

        if (endDate.HasValue)
        {
            query = query.Where(l => l.Timestamp <= endDate.Value);
        }

        var logs = await query
            .AsNoTracking()
            .OrderByDescending(l => l.Timestamp)
            .Take(limit)
            .ToListAsync();

        var json = JsonSerializer.Serialize(new
        {
            exportedAt = DateTime.UtcNow,
            count = logs.Count,
            logs = logs
        }, new JsonSerializerOptions { WriteIndented = true });

        var bytes = Encoding.UTF8.GetBytes(json);
        var filename = $"audit-logs-{DateTime.UtcNow:yyyy-MM-dd-HHmmss}.json";

        _logger.LogInformation("Exported {Count} audit logs to JSON", logs.Count);
        return File(bytes, "application/json", filename);
    }

    /// <summary>
    /// Get audit log statistics
    /// </summary>
    [HttpGet("stats")]
    public async Task<ActionResult<AuditLogStats>> GetStats(
        [FromQuery] string? appId = null,
        [FromQuery] int days = 7)
    {
        var startDate = DateTime.UtcNow.Date.AddDays(-days);
        var query = _db.AuditLogs.Where(l => l.Timestamp >= startDate);

        if (!string.IsNullOrEmpty(appId))
        {
            query = query.Where(l => l.AppId == appId);
        }

        var total = await query.CountAsync();

        var byAction = await query
            .GroupBy(l => l.Action)
            .Select(g => new ActionCount { Action = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(10)
            .ToListAsync();

        var byEntity = await query
            .Where(l => l.EntityType != null)
            .GroupBy(l => l.EntityType)
            .Select(g => new EntityTypeCount { EntityType = g.Key ?? "unknown", Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(10)
            .ToListAsync();

        var byDay = await query
            .GroupBy(l => l.Timestamp.Date)
            .Select(g => new DailyCount { Date = g.Key.ToString("yyyy-MM-dd"), Count = g.Count() })
            .OrderBy(x => x.Date)
            .ToListAsync();

        return new AuditLogStats
        {
            TotalLogs = total,
            DaysIncluded = days,
            ByAction = byAction,
            ByEntityType = byEntity,
            ByDay = byDay
        };
    }

    /// <summary>
    /// Get available actions for filtering
    /// </summary>
    [HttpGet("actions")]
    public async Task<ActionResult<List<string>>> GetActions([FromQuery] string? appId = null)
    {
        var query = _db.AuditLogs.AsQueryable();

        if (!string.IsNullOrEmpty(appId))
        {
            query = query.Where(l => l.AppId == appId);
        }

        var actions = await query
            .Select(l => l.Action)
            .Distinct()
            .OrderBy(a => a)
            .ToListAsync();

        return actions;
    }

    /// <summary>
    /// Get available entity types for filtering
    /// </summary>
    [HttpGet("entity-types")]
    public async Task<ActionResult<List<string>>> GetEntityTypes([FromQuery] string? appId = null)
    {
        var query = _db.AuditLogs.Where(l => l.EntityType != null);

        if (!string.IsNullOrEmpty(appId))
        {
            query = query.Where(l => l.AppId == appId);
        }

        var types = await query
            .Select(l => l.EntityType!)
            .Distinct()
            .OrderBy(t => t)
            .ToListAsync();

        return types;
    }
}

// DTOs
public class AuditLogResponse
{
    public List<AuditLog> Items { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int Limit { get; set; }
    public int TotalPages { get; set; }
}

public class AuditLogStats
{
    public int TotalLogs { get; set; }
    public int DaysIncluded { get; set; }
    public List<ActionCount> ByAction { get; set; } = new();
    public List<EntityTypeCount> ByEntityType { get; set; } = new();
    public List<DailyCount> ByDay { get; set; } = new();
}

public class ActionCount
{
    public string Action { get; set; } = "";
    public int Count { get; set; }
}

public class EntityTypeCount
{
    public string EntityType { get; set; } = "";
    public int Count { get; set; }
}

public class DailyCount
{
    public string Date { get; set; } = "";
    public int Count { get; set; }
}
