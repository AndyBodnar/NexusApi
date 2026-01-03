using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.DTOs;
using DevApi.Models;
using DevApi.Services;

namespace DevApi.Controllers;

[ApiController]
[Route("api/hub")]
[Authorize(Roles = "super_admin")]
public class HubController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IAuthService _authService;

    public HubController(AppDbContext db, IAuthService authService)
    {
        _db = db;
        _authService = authService;
    }

    /// <summary>
    /// Get dashboard statistics
    /// </summary>
    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard()
    {
        var totalApps = await _db.Apps.CountAsync();
        var activeApps = await _db.Apps.CountAsync(a => a.Status == "active");
        var totalUsers = await _db.AppUsers.CountAsync();
        var totalApiKeys = await _db.ApiKeys.CountAsync();
        var totalCampaigns = await _db.Campaigns.CountAsync();
        var totalLeads = await _db.Leads.CountAsync();
        var totalEmailsSent = await _db.EmailAccounts.SumAsync(e => e.TotalSent);

        var recentLogs = await _db.AuditLogs
            .AsNoTracking()
            .OrderByDescending(l => l.Timestamp)
            .Take(10)
            .Select(l => new RecentActivity(
                l.Id,
                l.Action,
                l.Details ?? l.Action,
                l.Timestamp,
                l.EntityId,
                l.EntityType
            ))
            .ToListAsync();

        return Ok(new DashboardStats(
            totalApps,
            activeApps,
            totalUsers,
            totalApiKeys,
            totalCampaigns,
            totalLeads,
            totalEmailsSent,
            recentLogs
        ));
    }

    #region Apps

    /// <summary>
    /// List all apps
    /// </summary>
    [HttpGet("apps")]
    public async Task<IActionResult> GetApps()
    {
        var apps = await _db.Apps
            .AsNoTracking()
            .Include(a => a.Users)
            .Include(a => a.Campaigns)
            .Select(a => new AppSummary(
                a.Id,
                a.Name,
                a.Slug,
                a.Description,
                a.Status,
                a.Users.Count,
                a.Campaigns.Count,
                a.CreatedAt
            ))
            .ToListAsync();

        return Ok(apps);
    }

    /// <summary>
    /// Get single app
    /// </summary>
    [HttpGet("apps/{id}")]
    public async Task<IActionResult> GetApp(string id)
    {
        var app = await _db.Apps
            .AsNoTracking()
            .Include(a => a.Users)
            .Include(a => a.Campaigns)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (app == null) return NotFound();

        return Ok(new AppSummary(
            app.Id,
            app.Name,
            app.Slug,
            app.Description,
            app.Status,
            app.Users.Count,
            app.Campaigns.Count,
            app.CreatedAt
        ));
    }

    /// <summary>
    /// Create new app
    /// </summary>
    [HttpPost("apps")]
    public async Task<IActionResult> CreateApp([FromBody] CreateAppRequest request)
    {
        var existingSlug = await _db.Apps.AnyAsync(a => a.Slug == request.Slug);
        if (existingSlug)
            return BadRequest(new { error = "Slug already exists" });

        var app = new App
        {
            Name = request.Name,
            Slug = request.Slug,
            Description = request.Description,
            Status = "active"
        };

        _db.Apps.Add(app);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetApp), new { id = app.Id }, new AppSummary(
            app.Id,
            app.Name,
            app.Slug,
            app.Description,
            app.Status,
            0,
            0,
            app.CreatedAt
        ));
    }

    /// <summary>
    /// Update app
    /// </summary>
    [HttpPut("apps/{id}")]
    public async Task<IActionResult> UpdateApp(string id, [FromBody] UpdateAppRequest request)
    {
        var app = await _db.Apps.FindAsync(id);
        if (app == null) return NotFound();

        if (request.Name != null) app.Name = request.Name;
        if (request.Description != null) app.Description = request.Description;
        if (request.Status != null) app.Status = request.Status;
        app.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return Ok(app);
    }

    /// <summary>
    /// Delete app
    /// </summary>
    [HttpDelete("apps/{id}")]
    public async Task<IActionResult> DeleteApp(string id)
    {
        var app = await _db.Apps.FindAsync(id);
        if (app == null) return NotFound();

        _db.Apps.Remove(app);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    #endregion

    #region Users

    /// <summary>
    /// List all users for an app
    /// </summary>
    [HttpGet("apps/{appId}/users")]
    public async Task<IActionResult> GetUsers(string appId)
    {
        var users = await _db.AppUsers
            .AsNoTracking()
            .Where(u => u.AppId == appId)
            .Select(u => new AppUserSummary(
                u.Id,
                u.Email,
                u.FirstName,
                u.LastName,
                u.Role,
                u.Status,
                u.LastLoginAt,
                u.CreatedAt
            ))
            .ToListAsync();

        return Ok(users);
    }

    /// <summary>
    /// Create user for app
    /// </summary>
    [HttpPost("apps/{appId}/users")]
    public async Task<IActionResult> CreateUser(string appId, [FromBody] CreateUserRequest request)
    {
        var app = await _db.Apps.FindAsync(appId);
        if (app == null) return NotFound(new { error = "App not found" });

        var existingUser = await _db.AppUsers.AnyAsync(u => u.AppId == appId && u.Email == request.Email);
        if (existingUser)
            return BadRequest(new { error = "User with this email already exists" });

        var user = new AppUser
        {
            AppId = appId,
            Email = request.Email,
            PasswordHash = _authService.HashPassword(request.Password),
            FirstName = request.FirstName,
            LastName = request.LastName,
            Role = request.Role,
            Status = "active"
        };

        _db.AppUsers.Add(user);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetUsers), new { appId }, new AppUserSummary(
            user.Id,
            user.Email,
            user.FirstName,
            user.LastName,
            user.Role,
            user.Status,
            user.LastLoginAt,
            user.CreatedAt
        ));
    }

    /// <summary>
    /// Update user
    /// </summary>
    [HttpPut("users/{id}")]
    public async Task<IActionResult> UpdateUser(string id, [FromBody] UpdateUserRequest request)
    {
        var user = await _db.AppUsers.FindAsync(id);
        if (user == null) return NotFound();

        if (request.FirstName != null) user.FirstName = request.FirstName;
        if (request.LastName != null) user.LastName = request.LastName;
        if (request.Role != null) user.Role = request.Role;
        if (request.Status != null) user.Status = request.Status;
        user.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return Ok(new AppUserSummary(
            user.Id,
            user.Email,
            user.FirstName,
            user.LastName,
            user.Role,
            user.Status,
            user.LastLoginAt,
            user.CreatedAt
        ));
    }

    /// <summary>
    /// Delete user
    /// </summary>
    [HttpDelete("users/{id}")]
    public async Task<IActionResult> DeleteUser(string id)
    {
        var user = await _db.AppUsers.FindAsync(id);
        if (user == null) return NotFound();

        _db.AppUsers.Remove(user);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    #endregion

    #region Audit Logs

    /// <summary>
    /// Get audit logs
    /// </summary>
    [HttpGet("logs")]
    public async Task<IActionResult> GetLogs(
        [FromQuery] string? action = null,
        [FromQuery] string? entityType = null,
        [FromQuery] int page = 1,
        [FromQuery] int limit = 50)
    {
        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrEmpty(action))
            query = query.Where(l => l.Action == action);
        if (!string.IsNullOrEmpty(entityType))
            query = query.Where(l => l.EntityType == entityType);

        var total = await query.CountAsync();
        var logs = await query
            .OrderByDescending(l => l.Timestamp)
            .Skip((page - 1) * limit)
            .Take(limit)
            .Select(l => new AuditLogEntry(
                l.Id,
                l.Action,
                l.EntityType,
                l.EntityId,
                l.Details,
                l.UserId,
                l.IpAddress,
                l.Timestamp
            ))
            .ToListAsync();

        return Ok(new { logs, total, page, limit });
    }

    #endregion
}
