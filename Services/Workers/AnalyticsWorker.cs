using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.Models;
using DevApi.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace DevApi.Services.Workers;

/// <summary>
/// Background worker that aggregates analytics data for dashboard metrics
/// Updates real-time metrics and generates daily/weekly reports
/// </summary>
public class AnalyticsWorker : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<AnalyticsWorker> _logger;
    private readonly IHubContext<DashboardHub> _dashboardHub;

    private static readonly TimeSpan MetricsUpdateInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DailyReportTime = TimeSpan.FromHours(1); // 1 AM UTC

    private DateTime _lastDailyReport = DateTime.MinValue;

    public AnalyticsWorker(
        IServiceProvider services,
        ILogger<AnalyticsWorker> logger,
        IHubContext<DashboardHub> dashboardHub)
    {
        _services = services;
        _logger = logger;
        _dashboardHub = dashboardHub;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Analytics Worker started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Update real-time metrics
                var metrics = await CollectMetricsAsync(stoppingToken);
                await BroadcastMetricsAsync(metrics);

                // Check for daily report
                await CheckDailyReportAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in Analytics Worker loop");
            }

            await Task.Delay(MetricsUpdateInterval, stoppingToken);
        }

        _logger.LogInformation("Analytics Worker stopped");
    }

    /// <summary>
    /// Collect current system metrics
    /// </summary>
    private async Task<DashboardMetrics> CollectMetricsAsync(CancellationToken stoppingToken)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var now = DateTime.UtcNow;
        var todayStart = now.Date;
        var weekStart = todayStart.AddDays(-(int)todayStart.DayOfWeek);
        var monthStart = new DateTime(now.Year, now.Month, 1);

        // Parallel queries for performance
        var leadsTask = db.Leads.CountAsync(stoppingToken);
        var leadsThisWeekTask = db.Leads.CountAsync(l => l.CreatedAt >= weekStart, stoppingToken);
        var leadsThisMonthTask = db.Leads.CountAsync(l => l.CreatedAt >= monthStart, stoppingToken);
        var qualifiedLeadsTask = db.Leads.CountAsync(l => l.Status == "qualified", stoppingToken);
        var contactedLeadsTask = db.Leads.CountAsync(l => l.Status == "contacted", stoppingToken);

        var campaignsTask = db.Campaigns.CountAsync(stoppingToken);
        var activeCampaignsTask = db.Campaigns.CountAsync(c => c.Status == "active", stoppingToken);

        var automationsTask = db.CampaignAutomations.CountAsync(a => a.Mode == AutomationMode.Autopilot, stoppingToken);
        var pausedAutomationsTask = db.CampaignAutomations.CountAsync(a => a.IsPaused, stoppingToken);

        var actionsCompletedTodayTask = db.AutomationActions.CountAsync(
            a => a.Status == AutomationActionStatus.Completed && a.CompletedAt >= todayStart,
            stoppingToken);
        var pendingActionsTask = db.AutomationActions.CountAsync(
            a => a.Status == AutomationActionStatus.Pending,
            stoppingToken);
        var awaitingApprovalTask = db.AutomationActions.CountAsync(
            a => a.Status == AutomationActionStatus.AwaitingApproval,
            stoppingToken);
        var failedActionsTodayTask = db.AutomationActions.CountAsync(
            a => a.Status == AutomationActionStatus.Failed && a.CreatedAt >= todayStart,
            stoppingToken);

        var emailsSentTodayTask = db.CampaignAutomations.SumAsync(a => a.EmailsSentToday, stoppingToken);

        var conversationsTask = db.BotConversations.CountAsync(stoppingToken);
        var activeConversationsTask = db.BotConversations.CountAsync(c => c.UpdatedAt >= now.AddHours(-24), stoppingToken);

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
        var avgScore = await db.Leads
            .Where(l => l.Score > 0)
            .Select(l => (double?)l.Score)
            .AverageAsync(stoppingToken) ?? 0;

        // Get conversion rate (qualified / total contacted)
        var contactedCount = await contactedLeadsTask;
        var qualifiedCount = await qualifiedLeadsTask;
        var conversionRate = contactedCount > 0 ? (double)qualifiedCount / contactedCount * 100 : 0;

        return new DashboardMetrics
        {
            // Lead metrics
            TotalLeads = await leadsTask,
            LeadsThisWeek = await leadsThisWeekTask,
            LeadsThisMonth = await leadsThisMonthTask,
            QualifiedLeads = qualifiedCount,
            ContactedLeads = contactedCount,
            AverageLeadScore = Math.Round(avgScore, 1),
            ConversionRate = Math.Round(conversionRate, 1),

            // Campaign metrics
            TotalCampaigns = await campaignsTask,
            ActiveCampaigns = await activeCampaignsTask,

            // Automation metrics
            AutopilotCampaigns = await automationsTask,
            PausedAutomations = await pausedAutomationsTask,
            ActionsCompletedToday = await actionsCompletedTodayTask,
            PendingActions = await pendingActionsTask,
            AwaitingApproval = await awaitingApprovalTask,
            FailedActionsToday = await failedActionsTodayTask,

            // Email metrics
            EmailsSentToday = await emailsSentTodayTask,

            // Chat metrics
            TotalConversations = await conversationsTask,
            ActiveConversations = await activeConversationsTask,

            // Timestamp
            Timestamp = now
        };
    }

    /// <summary>
    /// Broadcast metrics to all connected dashboard clients
    /// </summary>
    private async Task BroadcastMetricsAsync(DashboardMetrics metrics)
    {
        try
        {
            await _dashboardHub.Clients.All.SendAsync("MetricsUpdate", metrics);
            _logger.LogDebug("Broadcast metrics update to all clients");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to broadcast metrics");
        }
    }

    /// <summary>
    /// Check if daily report should be generated
    /// </summary>
    private async Task CheckDailyReportAsync(CancellationToken stoppingToken)
    {
        var now = DateTime.UtcNow;

        // Generate daily report at 1 AM UTC
        if (now.Hour == 1 && _lastDailyReport.Date < now.Date)
        {
            await GenerateDailyReportAsync(stoppingToken);
            _lastDailyReport = now;
        }
    }

    /// <summary>
    /// Generate and store daily analytics report
    /// </summary>
    private async Task GenerateDailyReportAsync(CancellationToken stoppingToken)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var yesterday = DateTime.UtcNow.Date.AddDays(-1);
        var dayEnd = yesterday.AddDays(1);

        try
        {
            // Collect yesterday's metrics
            var leadsCreated = await db.Leads
                .CountAsync(l => l.CreatedAt >= yesterday && l.CreatedAt < dayEnd, stoppingToken);

            var emailsSent = await db.AutomationActions
                .CountAsync(a => (a.Type == AutomationActionType.Email || a.Type == AutomationActionType.FollowUp) &&
                                a.Status == AutomationActionStatus.Completed &&
                                a.CompletedAt >= yesterday && a.CompletedAt < dayEnd,
                           stoppingToken);

            var actionsCompleted = await db.AutomationActions
                .CountAsync(a => a.Status == AutomationActionStatus.Completed &&
                                a.CompletedAt >= yesterday && a.CompletedAt < dayEnd,
                           stoppingToken);

            var leadsQualified = await db.Leads
                .CountAsync(l => l.Status == "qualified" &&
                               l.ScoredAt >= yesterday && l.ScoredAt < dayEnd,
                           stoppingToken);

            _logger.LogInformation(
                "Daily Report for {Date}: Leads={Leads}, Emails={Emails}, Actions={Actions}, Qualified={Qualified}",
                yesterday.ToString("yyyy-MM-dd"), leadsCreated, emailsSent, actionsCompleted, leadsQualified);

            // Store in audit log for history
            var auditLog = new AuditLog
            {
                Action = "DailyReport",
                EntityType = "Analytics",
                EntityId = yesterday.ToString("yyyy-MM-dd"),
                Details = System.Text.Json.JsonSerializer.Serialize(new
                {
                    date = yesterday,
                    leadsCreated,
                    emailsSent,
                    actionsCompleted,
                    leadsQualified
                })
            };

            db.AuditLogs.Add(auditLog);
            await db.SaveChangesAsync(stoppingToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to generate daily report");
        }
    }
}

/// <summary>
/// Real-time dashboard metrics DTO
/// </summary>
public class DashboardMetrics
{
    // Lead metrics
    public int TotalLeads { get; set; }
    public int LeadsThisWeek { get; set; }
    public int LeadsThisMonth { get; set; }
    public int QualifiedLeads { get; set; }
    public int ContactedLeads { get; set; }
    public double AverageLeadScore { get; set; }
    public double ConversionRate { get; set; }

    // Campaign metrics
    public int TotalCampaigns { get; set; }
    public int ActiveCampaigns { get; set; }

    // Automation metrics
    public int AutopilotCampaigns { get; set; }
    public int PausedAutomations { get; set; }
    public int ActionsCompletedToday { get; set; }
    public int PendingActions { get; set; }
    public int AwaitingApproval { get; set; }
    public int FailedActionsToday { get; set; }

    // Email metrics
    public int EmailsSentToday { get; set; }

    // Chat metrics
    public int TotalConversations { get; set; }
    public int ActiveConversations { get; set; }

    // Meta
    public DateTime Timestamp { get; set; }
}
