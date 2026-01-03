using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using DevApi.Data;

namespace DevApi.Controllers;

/// <summary>
/// Health check endpoints for monitoring and load balancer probes.
/// </summary>
[ApiController]
[Route("api/health")]
public class HealthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<HealthController> _logger;
    private readonly IConfiguration _config;

    public HealthController(AppDbContext db, ILogger<HealthController> logger, IConfiguration config)
    {
        _db = db;
        _logger = logger;
        _config = config;
    }

    /// <summary>
    /// Basic health check - returns 200 if API is running
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    [ResponseCache(Duration = 5, Location = ResponseCacheLocation.Any)]
    public IActionResult Health()
    {
        return Ok(new
        {
            status = "healthy",
            timestamp = DateTime.UtcNow,
            version = GetType().Assembly.GetName().Version?.ToString() ?? "1.0.0"
        });
    }

    /// <summary>
    /// Detailed health check - checks all dependencies
    /// </summary>
    [HttpGet("detailed")]
    [Authorize(Roles = "super_admin")]
    public async Task<IActionResult> DetailedHealth()
    {
        var checks = new List<HealthCheckResult>();
        var overallHealthy = true;

        // Database check
        var dbCheck = await CheckDatabaseAsync();
        checks.Add(dbCheck);
        if (!dbCheck.Healthy) overallHealthy = false;

        // Memory check
        var memoryCheck = CheckMemory();
        checks.Add(memoryCheck);
        if (!memoryCheck.Healthy) overallHealthy = false;

        // Disk check (if applicable)
        var diskCheck = CheckDisk();
        checks.Add(diskCheck);
        if (!diskCheck.Healthy) overallHealthy = false;

        return Ok(new
        {
            status = overallHealthy ? "healthy" : "degraded",
            timestamp = DateTime.UtcNow,
            version = GetType().Assembly.GetName().Version?.ToString() ?? "1.0.0",
            uptime = GetUptime(),
            checks
        });
    }

    /// <summary>
    /// Readiness check - for Kubernetes readiness probes
    /// </summary>
    [HttpGet("ready")]
    [AllowAnonymous]
    public async Task<IActionResult> Ready()
    {
        try
        {
            // Quick DB connectivity check
            await _db.Database.CanConnectAsync();
            return Ok(new { status = "ready" });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Readiness check failed");
            return StatusCode(503, new { status = "not_ready", error = "Database unavailable" });
        }
    }

    /// <summary>
    /// Liveness check - for Kubernetes liveness probes
    /// </summary>
    [HttpGet("live")]
    [AllowAnonymous]
    public IActionResult Live()
    {
        return Ok(new { status = "alive" });
    }

    private async Task<HealthCheckResult> CheckDatabaseAsync()
    {
        var startTime = DateTime.UtcNow;
        try
        {
            await _db.Database.CanConnectAsync();
            var responseTime = (DateTime.UtcNow - startTime).TotalMilliseconds;

            // Get some stats
            var userCount = await _db.AppUsers.CountAsync();
            var appCount = await _db.Apps.CountAsync();

            return new HealthCheckResult
            {
                Name = "Database",
                Healthy = true,
                ResponseTimeMs = responseTime,
                Details = new { userCount, appCount, provider = "SQLite" }
            };
        }
        catch (Exception ex)
        {
            return new HealthCheckResult
            {
                Name = "Database",
                Healthy = false,
                ResponseTimeMs = (DateTime.UtcNow - startTime).TotalMilliseconds,
                Error = ex.Message
            };
        }
    }

    private static HealthCheckResult CheckMemory()
    {
        var process = System.Diagnostics.Process.GetCurrentProcess();
        var memoryMb = process.WorkingSet64 / 1024 / 1024;
        var gcMemory = GC.GetTotalMemory(false) / 1024 / 1024;

        // Consider unhealthy if using more than 1GB
        var healthy = memoryMb < 1024;

        return new HealthCheckResult
        {
            Name = "Memory",
            Healthy = healthy,
            Details = new
            {
                workingSetMb = memoryMb,
                gcMemoryMb = gcMemory,
                gen0Collections = GC.CollectionCount(0),
                gen1Collections = GC.CollectionCount(1),
                gen2Collections = GC.CollectionCount(2)
            }
        };
    }

    private static HealthCheckResult CheckDisk()
    {
        try
        {
            var currentDir = Directory.GetCurrentDirectory();
            var drive = new DriveInfo(Path.GetPathRoot(currentDir) ?? "C:");

            var freeSpaceGb = drive.AvailableFreeSpace / 1024 / 1024 / 1024;
            var totalSpaceGb = drive.TotalSize / 1024 / 1024 / 1024;
            var usedPercent = (double)(drive.TotalSize - drive.AvailableFreeSpace) / drive.TotalSize * 100;

            // Consider unhealthy if less than 1GB free or more than 95% used
            var healthy = freeSpaceGb >= 1 && usedPercent < 95;

            return new HealthCheckResult
            {
                Name = "Disk",
                Healthy = healthy,
                Details = new
                {
                    freeSpaceGb,
                    totalSpaceGb,
                    usedPercent = Math.Round(usedPercent, 2)
                }
            };
        }
        catch
        {
            return new HealthCheckResult
            {
                Name = "Disk",
                Healthy = true,
                Details = new { note = "Disk check not available" }
            };
        }
    }

    private static string GetUptime()
    {
        var process = System.Diagnostics.Process.GetCurrentProcess();
        var uptime = DateTime.Now - process.StartTime;
        return $"{uptime.Days}d {uptime.Hours}h {uptime.Minutes}m";
    }
}

public class HealthCheckResult
{
    public string Name { get; set; } = "";
    public bool Healthy { get; set; }
    public double? ResponseTimeMs { get; set; }
    public string? Error { get; set; }
    public object? Details { get; set; }
}
