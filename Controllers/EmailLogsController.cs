using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using DevApi.Data;
using DevApi.Models;

namespace DevApi.Controllers;

[ApiController]
[Route("api/email-logs")]
[Authorize]
public class EmailLogsController : ControllerBase
{
    private readonly AppDbContext _db;

    public EmailLogsController(AppDbContext db)
    {
        _db = db;
    }

    private string? GetAppId() => User.FindFirst("appId")?.Value;

    /// <summary>
    /// List email logs with filtering and pagination
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetEmailLogs(
        [FromQuery] string? campaignId = null,
        [FromQuery] string? leadId = null,
        [FromQuery] string? emailAccountId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? toEmail = null,
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] int page = 1,
        [FromQuery] int limit = 50)
    {
        var appId = GetAppId();

        var query = _db.EmailLogs
            .AsNoTracking()
            .Include(e => e.EmailAccount)
            .AsQueryable();

        // App-level access control
        if (appId != null)
        {
            query = query.Where(e => e.EmailAccount != null && e.EmailAccount.AppId == appId);
        }

        // Apply filters
        if (!string.IsNullOrEmpty(campaignId))
            query = query.Where(e => e.CampaignId == campaignId);

        if (!string.IsNullOrEmpty(leadId))
            query = query.Where(e => e.LeadId == leadId);

        if (!string.IsNullOrEmpty(emailAccountId))
            query = query.Where(e => e.EmailAccountId == emailAccountId);

        if (!string.IsNullOrEmpty(status))
            query = query.Where(e => e.Status == status);

        if (!string.IsNullOrEmpty(toEmail))
            query = query.Where(e => e.ToEmail.Contains(toEmail));

        if (fromDate.HasValue)
            query = query.Where(e => e.SentAt >= fromDate.Value);

        if (toDate.HasValue)
            query = query.Where(e => e.SentAt <= toDate.Value);

        var total = await query.CountAsync();
        var logs = await query
            .OrderByDescending(e => e.SentAt)
            .Skip((page - 1) * limit)
            .Take(limit)
            .Select(e => new EmailLogSummary(
                e.Id,
                e.EmailAccountId,
                e.PersonaId,
                e.LeadId,
                e.CampaignId,
                e.ToEmail,
                e.Subject,
                e.Status,
                e.MessageId,
                e.Error,
                e.SentAt,
                e.DeliveredAt,
                e.OpenedAt,
                e.ClickedAt,
                e.RepliedAt,
                e.BouncedAt
            ))
            .ToListAsync();

        return Ok(new
        {
            logs,
            total,
            page,
            limit,
            totalPages = (int)Math.Ceiling((double)total / limit)
        });
    }

    /// <summary>
    /// Get a single email log by ID
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetEmailLog(string id)
    {
        var appId = GetAppId();

        var log = await _db.EmailLogs
            .AsNoTracking()
            .Include(e => e.EmailAccount)
            .FirstOrDefaultAsync(e => e.Id == id);

        if (log == null)
            return NotFound(new { error = "Email log not found" });

        // Ownership check
        if (appId != null && log.EmailAccount?.AppId != appId)
            return NotFound(new { error = "Email log not found" });

        return Ok(new EmailLogSummary(
            log.Id,
            log.EmailAccountId,
            log.PersonaId,
            log.LeadId,
            log.CampaignId,
            log.ToEmail,
            log.Subject,
            log.Status,
            log.MessageId,
            log.Error,
            log.SentAt,
            log.DeliveredAt,
            log.OpenedAt,
            log.ClickedAt,
            log.RepliedAt,
            log.BouncedAt
        ));
    }

    /// <summary>
    /// Get email statistics for a campaign
    /// </summary>
    [HttpGet("stats/campaign/{campaignId}")]
    public async Task<IActionResult> GetCampaignEmailStats(string campaignId)
    {
        var appId = GetAppId();

        // Verify campaign ownership
        var campaign = await _db.Campaigns.FindAsync(campaignId);
        if (campaign == null)
            return NotFound(new { error = "Campaign not found" });

        if (appId != null && campaign.AppId != appId)
            return NotFound(new { error = "Campaign not found" });

        var logs = await _db.EmailLogs
            .AsNoTracking()
            .Where(e => e.CampaignId == campaignId)
            .ToListAsync();

        var stats = new EmailStats(
            TotalSent: logs.Count,
            Delivered: logs.Count(l => l.Status == "delivered" || l.DeliveredAt != null),
            Opened: logs.Count(l => l.Status == "opened" || l.OpenedAt != null),
            Clicked: logs.Count(l => l.Status == "clicked" || l.ClickedAt != null),
            Replied: logs.Count(l => l.Status == "replied" || l.RepliedAt != null),
            Bounced: logs.Count(l => l.Status == "bounced" || l.BouncedAt != null),
            Failed: logs.Count(l => l.Status == "failed"),
            OpenRate: logs.Count > 0 ? Math.Round((double)logs.Count(l => l.OpenedAt != null) / logs.Count * 100, 2) : 0,
            ClickRate: logs.Count > 0 ? Math.Round((double)logs.Count(l => l.ClickedAt != null) / logs.Count * 100, 2) : 0,
            ReplyRate: logs.Count > 0 ? Math.Round((double)logs.Count(l => l.RepliedAt != null) / logs.Count * 100, 2) : 0,
            BounceRate: logs.Count > 0 ? Math.Round((double)logs.Count(l => l.BouncedAt != null) / logs.Count * 100, 2) : 0
        );

        return Ok(stats);
    }

    /// <summary>
    /// Get email statistics for an email account
    /// </summary>
    [HttpGet("stats/account/{accountId}")]
    public async Task<IActionResult> GetAccountEmailStats(string accountId)
    {
        var appId = GetAppId();

        // Verify account ownership
        var account = await _db.EmailAccounts.FindAsync(accountId);
        if (account == null)
            return NotFound(new { error = "Email account not found" });

        if (appId != null && account.AppId != appId)
            return NotFound(new { error = "Email account not found" });

        var logs = await _db.EmailLogs
            .AsNoTracking()
            .Where(e => e.EmailAccountId == accountId)
            .ToListAsync();

        var stats = new EmailStats(
            TotalSent: logs.Count,
            Delivered: logs.Count(l => l.Status == "delivered" || l.DeliveredAt != null),
            Opened: logs.Count(l => l.Status == "opened" || l.OpenedAt != null),
            Clicked: logs.Count(l => l.Status == "clicked" || l.ClickedAt != null),
            Replied: logs.Count(l => l.Status == "replied" || l.RepliedAt != null),
            Bounced: logs.Count(l => l.Status == "bounced" || l.BouncedAt != null),
            Failed: logs.Count(l => l.Status == "failed"),
            OpenRate: logs.Count > 0 ? Math.Round((double)logs.Count(l => l.OpenedAt != null) / logs.Count * 100, 2) : 0,
            ClickRate: logs.Count > 0 ? Math.Round((double)logs.Count(l => l.ClickedAt != null) / logs.Count * 100, 2) : 0,
            ReplyRate: logs.Count > 0 ? Math.Round((double)logs.Count(l => l.RepliedAt != null) / logs.Count * 100, 2) : 0,
            BounceRate: logs.Count > 0 ? Math.Round((double)logs.Count(l => l.BouncedAt != null) / logs.Count * 100, 2) : 0
        );

        return Ok(stats);
    }

    /// <summary>
    /// Get daily email activity for charts
    /// </summary>
    [HttpGet("activity")]
    public async Task<IActionResult> GetEmailActivity(
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
        [FromQuery] string? campaignId = null)
    {
        var appId = GetAppId();

        var query = _db.EmailLogs
            .AsNoTracking()
            .Include(e => e.EmailAccount)
            .AsQueryable();

        if (appId != null)
            query = query.Where(e => e.EmailAccount != null && e.EmailAccount.AppId == appId);

        if (!string.IsNullOrEmpty(campaignId))
            query = query.Where(e => e.CampaignId == campaignId);

        var from = fromDate ?? DateTime.UtcNow.AddDays(-30);
        var to = toDate ?? DateTime.UtcNow;

        query = query.Where(e => e.SentAt >= from && e.SentAt <= to);

        var logs = await query.ToListAsync();

        var activity = logs
            .GroupBy(e => e.SentAt.Date)
            .Select(g => new DailyEmailActivity(
                Date: g.Key,
                Sent: g.Count(),
                Delivered: g.Count(l => l.DeliveredAt != null),
                Opened: g.Count(l => l.OpenedAt != null),
                Clicked: g.Count(l => l.ClickedAt != null),
                Replied: g.Count(l => l.RepliedAt != null),
                Bounced: g.Count(l => l.BouncedAt != null)
            ))
            .OrderBy(a => a.Date)
            .ToList();

        return Ok(activity);
    }
}

// DTOs
public record EmailLogSummary(
    string Id,
    string EmailAccountId,
    string? PersonaId,
    string? LeadId,
    string? CampaignId,
    string ToEmail,
    string Subject,
    string Status,
    string? MessageId,
    string? Error,
    DateTime SentAt,
    DateTime? DeliveredAt,
    DateTime? OpenedAt,
    DateTime? ClickedAt,
    DateTime? RepliedAt,
    DateTime? BouncedAt
);

public record EmailStats(
    int TotalSent,
    int Delivered,
    int Opened,
    int Clicked,
    int Replied,
    int Bounced,
    int Failed,
    double OpenRate,
    double ClickRate,
    double ReplyRate,
    double BounceRate
);

public record DailyEmailActivity(
    DateTime Date,
    int Sent,
    int Delivered,
    int Opened,
    int Clicked,
    int Replied,
    int Bounced
);
