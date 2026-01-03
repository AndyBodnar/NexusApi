using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.Models;
using DevApi.Services.Workers;

namespace DevApi.Controllers;

/// <summary>
/// Provides analytics and reporting endpoints for dashboard metrics, campaign performance, and activity tracking.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
[ResponseCache(Duration = 60, VaryByQueryKeys = new[] { "*" }, Location = ResponseCacheLocation.Client)]
public class AnalyticsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<AnalyticsController> _logger;

    public AnalyticsController(AppDbContext db, ILogger<AnalyticsController> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// Get current dashboard metrics
    /// </summary>
    [HttpGet("dashboard")]
    public async Task<ActionResult<DashboardMetrics>> GetDashboardMetrics()
    {
        var now = DateTime.UtcNow;
        var todayStart = now.Date;
        var weekStart = todayStart.AddDays(-(int)todayStart.DayOfWeek);
        var monthStart = new DateTime(now.Year, now.Month, 1);

        // Parallel queries for performance
        var leadsTask = _db.Leads.CountAsync();
        var leadsThisWeekTask = _db.Leads.CountAsync(l => l.CreatedAt >= weekStart);
        var leadsThisMonthTask = _db.Leads.CountAsync(l => l.CreatedAt >= monthStart);
        var qualifiedLeadsTask = _db.Leads.CountAsync(l => l.Status == "qualified");
        var contactedLeadsTask = _db.Leads.CountAsync(l => l.Status == "contacted");

        var campaignsTask = _db.Campaigns.CountAsync();
        var activeCampaignsTask = _db.Campaigns.CountAsync(c => c.Status == "active");

        var automationsTask = _db.CampaignAutomations.CountAsync(a => a.Mode == AutomationMode.Autopilot);
        var pausedAutomationsTask = _db.CampaignAutomations.CountAsync(a => a.IsPaused);

        var actionsCompletedTodayTask = _db.AutomationActions.CountAsync(
            a => a.Status == AutomationActionStatus.Completed && a.CompletedAt >= todayStart);
        var pendingActionsTask = _db.AutomationActions.CountAsync(
            a => a.Status == AutomationActionStatus.Pending);
        var awaitingApprovalTask = _db.AutomationActions.CountAsync(
            a => a.Status == AutomationActionStatus.AwaitingApproval);
        var failedActionsTodayTask = _db.AutomationActions.CountAsync(
            a => a.Status == AutomationActionStatus.Failed && a.CreatedAt >= todayStart);

        var emailsSentTodayTask = _db.CampaignAutomations.SumAsync(a => a.EmailsSentToday);

        var conversationsTask = _db.BotConversations.CountAsync();
        var activeConversationsTask = _db.BotConversations.CountAsync(c => c.UpdatedAt >= now.AddHours(-24));

        // Wait for all queries
        await Task.WhenAll(
            leadsTask, leadsThisWeekTask, leadsThisMonthTask, qualifiedLeadsTask, contactedLeadsTask,
            campaignsTask, activeCampaignsTask,
            automationsTask, pausedAutomationsTask,
            actionsCompletedTodayTask, pendingActionsTask, awaitingApprovalTask, failedActionsTodayTask,
            emailsSentTodayTask,
            conversationsTask, activeConversationsTask
        );

        // Get average lead score
        var avgScore = await _db.Leads
            .Where(l => l.Score > 0)
            .Select(l => (double?)l.Score)
            .AverageAsync() ?? 0;

        // Get conversion rate (qualified / total contacted)
        var contactedCount = await contactedLeadsTask;
        var qualifiedCount = await qualifiedLeadsTask;
        var conversionRate = contactedCount > 0 ? (double)qualifiedCount / contactedCount * 100 : 0;

        return new DashboardMetrics
        {
            TotalLeads = await leadsTask,
            LeadsThisWeek = await leadsThisWeekTask,
            LeadsThisMonth = await leadsThisMonthTask,
            QualifiedLeads = qualifiedCount,
            ContactedLeads = contactedCount,
            AverageLeadScore = Math.Round(avgScore, 1),
            ConversionRate = Math.Round(conversionRate, 1),
            TotalCampaigns = await campaignsTask,
            ActiveCampaigns = await activeCampaignsTask,
            AutopilotCampaigns = await automationsTask,
            PausedAutomations = await pausedAutomationsTask,
            ActionsCompletedToday = await actionsCompletedTodayTask,
            PendingActions = await pendingActionsTask,
            AwaitingApproval = await awaitingApprovalTask,
            FailedActionsToday = await failedActionsTodayTask,
            EmailsSentToday = await emailsSentTodayTask,
            TotalConversations = await conversationsTask,
            ActiveConversations = await activeConversationsTask,
            Timestamp = now
        };
    }

    /// <summary>
    /// Get lead statistics over time for charts
    /// </summary>
    [HttpGet("leads/timeline")]
    public async Task<ActionResult<List<TimelineDataPoint>>> GetLeadTimeline(
        [FromQuery] int days = 30)
    {
        var startDate = DateTime.UtcNow.Date.AddDays(-days);
        var endDate = DateTime.UtcNow.Date.AddDays(1);

        // Single query with GroupBy instead of N+1 queries in loop
        var leadsByDate = await _db.Leads
            .AsNoTracking()
            .Where(l => l.CreatedAt >= startDate && l.CreatedAt < endDate)
            .GroupBy(l => l.CreatedAt.Date)
            .Select(g => new { Date = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Date, x => x.Count);

        // Build complete timeline including days with no leads
        var data = new List<TimelineDataPoint>();
        for (int i = 0; i <= days; i++)
        {
            var date = startDate.AddDays(i);
            data.Add(new TimelineDataPoint
            {
                Date = date.ToString("yyyy-MM-dd"),
                Value = leadsByDate.GetValueOrDefault(date, 0)
            });
        }

        return data;
    }

    /// <summary>
    /// Get campaign performance metrics
    /// </summary>
    [HttpGet("campaigns/performance")]
    public async Task<ActionResult<List<CampaignAnalytics>>> GetCampaignPerformance()
    {
        // Single query with aggregation - no N+1
        var result = await _db.Campaigns
            .AsNoTracking()
            .OrderByDescending(c => c.CreatedAt)
            .Take(10)
            .Select(c => new
            {
                c.Id,
                c.Name,
                TotalLeads = c.Leads.Count(),
                QualifiedLeads = c.Leads.Count(l => l.Status == "qualified"),
                TotalEmails = c.Leads.Sum(l => l.EmailsSent),
                TotalOpened = c.Leads.Sum(l => l.EmailsOpened),
                TotalClicked = c.Leads.Sum(l => l.EmailsClicked),
                TotalReplies = c.Leads.Sum(l => l.Replies)
            })
            .ToListAsync();

        return result.Select(c => new CampaignAnalytics
        {
            CampaignId = c.Id,
            CampaignName = c.Name,
            TotalLeads = c.TotalLeads,
            QualifiedLeads = c.QualifiedLeads,
            EmailsSent = c.TotalEmails,
            EmailsOpened = c.TotalOpened,
            EmailsClicked = c.TotalClicked,
            Replies = c.TotalReplies,
            OpenRate = c.TotalEmails > 0 ? Math.Round((double)c.TotalOpened / c.TotalEmails * 100, 1) : 0,
            ClickRate = c.TotalEmails > 0 ? Math.Round((double)c.TotalClicked / c.TotalEmails * 100, 1) : 0,
            ReplyRate = c.TotalEmails > 0 ? Math.Round((double)c.TotalReplies / c.TotalEmails * 100, 1) : 0
        }).ToList();
    }

    /// <summary>
    /// Get lead source breakdown
    /// </summary>
    [HttpGet("leads/sources")]
    public async Task<ActionResult<List<SourceBreakdown>>> GetLeadSources()
    {
        var sources = await _db.Leads
            .AsNoTracking()
            .GroupBy(l => l.Source)
            .Select(g => new SourceBreakdown
            {
                Source = g.Key,
                Count = g.Count(),
                Percentage = 0
            })
            .ToListAsync();

        var total = sources.Sum(s => s.Count);
        foreach (var source in sources)
        {
            source.Percentage = total > 0 ? Math.Round((double)source.Count / total * 100, 1) : 0;
        }

        return sources;
    }

    /// <summary>
    /// Get lead status breakdown
    /// </summary>
    [HttpGet("leads/statuses")]
    public async Task<ActionResult<List<StatusBreakdown>>> GetLeadStatuses()
    {
        var statuses = await _db.Leads
            .AsNoTracking()
            .GroupBy(l => l.Status)
            .Select(g => new StatusBreakdown
            {
                Status = g.Key,
                Count = g.Count(),
                Percentage = 0
            })
            .ToListAsync();

        var total = statuses.Sum(s => s.Count);
        foreach (var status in statuses)
        {
            status.Percentage = total > 0 ? Math.Round((double)status.Count / total * 100, 1) : 0;
        }

        return statuses;
    }

    /// <summary>
    /// Get automation action statistics
    /// </summary>
    [HttpGet("automation/stats")]
    public async Task<ActionResult<AutomationStats>> GetAutomationStats()
    {
        var now = DateTime.UtcNow;
        var todayStart = now.Date;
        var weekStart = todayStart.AddDays(-(int)todayStart.DayOfWeek);

        return new AutomationStats
        {
            TotalActions = await _db.AutomationActions.CountAsync(),
            CompletedToday = await _db.AutomationActions
                .CountAsync(a => a.Status == AutomationActionStatus.Completed && a.CompletedAt >= todayStart),
            CompletedThisWeek = await _db.AutomationActions
                .CountAsync(a => a.Status == AutomationActionStatus.Completed && a.CompletedAt >= weekStart),
            PendingActions = await _db.AutomationActions
                .CountAsync(a => a.Status == AutomationActionStatus.Pending),
            AwaitingApproval = await _db.AutomationActions
                .CountAsync(a => a.Status == AutomationActionStatus.AwaitingApproval),
            FailedActions = await _db.AutomationActions
                .CountAsync(a => a.Status == AutomationActionStatus.Failed),
            EmailActions = await _db.AutomationActions
                .CountAsync(a => a.Type == AutomationActionType.Email),
            FollowUpActions = await _db.AutomationActions
                .CountAsync(a => a.Type == AutomationActionType.FollowUp),
            ScrapeActions = await _db.AutomationActions
                .CountAsync(a => a.Type == AutomationActionType.Scrape)
        };
    }

    /// <summary>
    /// Get recent activity feed
    /// </summary>
    [HttpGet("activity")]
    public async Task<ActionResult<List<ActivityItem>>> GetRecentActivity(
        [FromQuery] int limit = 50)
    {
        var activities = new List<ActivityItem>();

        // Recent completed actions
        var recentActions = await _db.AutomationActions
            .AsNoTracking()
            .Where(a => a.Status == AutomationActionStatus.Completed)
            .OrderByDescending(a => a.CompletedAt)
            .Take(limit / 2)
            .Select(a => new ActivityItem
            {
                Id = a.Id,
                Type = "automation",
                Action = a.Type.ToString(),
                Description = $"{a.Type} action completed",
                CampaignId = a.CampaignId,
                LeadId = a.LeadId,
                Timestamp = a.CompletedAt ?? a.CreatedAt
            })
            .ToListAsync();

        activities.AddRange(recentActions);

        // Recent leads
        var recentLeads = await _db.Leads
            .AsNoTracking()
            .OrderByDescending(l => l.CreatedAt)
            .Take(limit / 2)
            .Select(l => new ActivityItem
            {
                Id = l.Id,
                Type = "lead",
                Action = "created",
                Description = $"New lead: {l.Name} ({l.Company})",
                CampaignId = l.CampaignId,
                LeadId = l.Id,
                Timestamp = l.CreatedAt
            })
            .ToListAsync();

        activities.AddRange(recentLeads);

        return activities.OrderByDescending(a => a.Timestamp).Take(limit).ToList();
    }

    /// <summary>
    /// Get daily report for a specific date
    /// </summary>
    [HttpGet("reports/daily")]
    public async Task<ActionResult<DailyReport>> GetDailyReport(
        [FromQuery] DateTime? date = null)
    {
        var targetDate = date?.Date ?? DateTime.UtcNow.Date.AddDays(-1);
        var nextDate = targetDate.AddDays(1);

        return new DailyReport
        {
            Date = targetDate,
            LeadsCreated = await _db.Leads
                .CountAsync(l => l.CreatedAt >= targetDate && l.CreatedAt < nextDate),
            LeadsQualified = await _db.Leads
                .CountAsync(l => l.Status == "qualified" && l.ScoredAt >= targetDate && l.ScoredAt < nextDate),
            EmailsSent = await _db.AutomationActions
                .CountAsync(a => (a.Type == AutomationActionType.Email || a.Type == AutomationActionType.FollowUp) &&
                                a.Status == AutomationActionStatus.Completed &&
                                a.CompletedAt >= targetDate && a.CompletedAt < nextDate),
            ActionsCompleted = await _db.AutomationActions
                .CountAsync(a => a.Status == AutomationActionStatus.Completed &&
                                a.CompletedAt >= targetDate && a.CompletedAt < nextDate),
            ActionsFailed = await _db.AutomationActions
                .CountAsync(a => a.Status == AutomationActionStatus.Failed &&
                                a.CreatedAt >= targetDate && a.CreatedAt < nextDate)
        };
    }
}

// DTOs for analytics endpoints

public class TimelineDataPoint
{
    public string Date { get; set; } = "";
    public int Value { get; set; }
}

public class CampaignAnalytics
{
    public string CampaignId { get; set; } = "";
    public string CampaignName { get; set; } = "";
    public int TotalLeads { get; set; }
    public int QualifiedLeads { get; set; }
    public int EmailsSent { get; set; }
    public int EmailsOpened { get; set; }
    public int EmailsClicked { get; set; }
    public int Replies { get; set; }
    public double OpenRate { get; set; }
    public double ClickRate { get; set; }
    public double ReplyRate { get; set; }
}

public class SourceBreakdown
{
    public string Source { get; set; } = "";
    public int Count { get; set; }
    public double Percentage { get; set; }
}

public class StatusBreakdown
{
    public string Status { get; set; } = "";
    public int Count { get; set; }
    public double Percentage { get; set; }
}

public class AutomationStats
{
    public int TotalActions { get; set; }
    public int CompletedToday { get; set; }
    public int CompletedThisWeek { get; set; }
    public int PendingActions { get; set; }
    public int AwaitingApproval { get; set; }
    public int FailedActions { get; set; }
    public int EmailActions { get; set; }
    public int FollowUpActions { get; set; }
    public int ScrapeActions { get; set; }
}

public class ActivityItem
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string Action { get; set; } = "";
    public string Description { get; set; } = "";
    public string? CampaignId { get; set; }
    public string? LeadId { get; set; }
    public DateTime Timestamp { get; set; }
}

public class DailyReport
{
    public DateTime Date { get; set; }
    public int LeadsCreated { get; set; }
    public int LeadsQualified { get; set; }
    public int EmailsSent { get; set; }
    public int ActionsCompleted { get; set; }
    public int ActionsFailed { get; set; }
}
