using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.Models;
using DevApi.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace DevApi.Services.Workers;

/// <summary>
/// Background worker that processes automation actions for Autopilot campaigns
/// Runs continuously and checks for pending actions to execute
/// </summary>
public class AutomationWorker : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<AutomationWorker> _logger;
    private readonly IHubContext<AutomationHub> _automationHub;
    private readonly IHubContext<DashboardHub> _dashboardHub;

    // Processing intervals
    private static readonly TimeSpan ActionProcessInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CounterResetCheckInterval = TimeSpan.FromMinutes(1);

    private DateTime _lastHourlyReset = DateTime.MinValue;
    private DateTime _lastDailyReset = DateTime.MinValue;

    public AutomationWorker(
        IServiceProvider services,
        ILogger<AutomationWorker> logger,
        IHubContext<AutomationHub> automationHub,
        IHubContext<DashboardHub> dashboardHub)
    {
        _services = services;
        _logger = logger;
        _automationHub = automationHub;
        _dashboardHub = dashboardHub;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Automation Worker started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Check and reset counters
                await CheckAndResetCountersAsync();

                // Process pending actions
                await ProcessPendingActionsAsync(stoppingToken);

                // Schedule follow-ups
                await ScheduleFollowUpsAsync(stoppingToken);

                // Process scraping queue (if enabled)
                await ProcessScrapingQueueAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in Automation Worker loop");
            }

            await Task.Delay(ActionProcessInterval, stoppingToken);
        }

        _logger.LogInformation("Automation Worker stopped");
    }

    /// <summary>
    /// Process all pending automation actions across campaigns
    /// </summary>
    private async Task ProcessPendingActionsAsync(CancellationToken stoppingToken)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var automationService = scope.ServiceProvider.GetRequiredService<AutomationService>();

        // Get all active autopilot campaigns
        var autopilotCampaigns = await db.CampaignAutomations
            .AsNoTracking()
            .Where(a => a.Mode == AutomationMode.Autopilot && !a.IsPaused)
            .Select(a => a.CampaignId)
            .ToListAsync(stoppingToken);

        foreach (var campaignId in autopilotCampaigns)
        {
            if (stoppingToken.IsCancellationRequested) break;

            try
            {
                var action = await automationService.ExecuteNextActionAsync(campaignId);

                if (action != null)
                {
                    _logger.LogInformation(
                        "Executed {ActionType} action for campaign {CampaignId}: {Status}",
                        action.Type, campaignId, action.Status);

                    // Notify via SignalR
                    await NotifyActionExecutedAsync(campaignId, action);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process actions for campaign {CampaignId}", campaignId);
            }
        }
    }

    /// <summary>
    /// Schedule follow-up emails for leads that haven't responded
    /// </summary>
    private async Task ScheduleFollowUpsAsync(CancellationToken stoppingToken)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var automationService = scope.ServiceProvider.GetRequiredService<AutomationService>();

        // Get campaigns with automation enabled
        var automations = await db.CampaignAutomations
            .Where(a => (a.Mode == AutomationMode.Autopilot || a.Mode == AutomationMode.Assisted) && !a.IsPaused)
            .ToListAsync(stoppingToken);

        foreach (var automation in automations)
        {
            if (stoppingToken.IsCancellationRequested) break;

            try
            {
                // Find leads needing follow-up
                var followUpDue = DateTime.UtcNow.AddDays(-automation.FollowUpDays);
                var leads = await db.Leads
                    .Where(l => l.CampaignId == automation.CampaignId &&
                               l.Status == "contacted" &&
                               l.LastContactedAt <= followUpDue &&
                               l.FollowUpCount < automation.MaxFollowUps)
                    .Take(10) // Batch limit
                    .ToListAsync(stoppingToken);

                // Batch check: get lead IDs that already have pending follow-ups (single query)
                var leadIds = leads.Select(l => l.Id).ToList();
                var leadsWithPendingActions = await db.AutomationActions
                    .AsNoTracking()
                    .Where(a => a.LeadId != null &&
                               leadIds.Contains(a.LeadId) &&
                               a.Type == AutomationActionType.FollowUp &&
                               (a.Status == AutomationActionStatus.Pending ||
                                a.Status == AutomationActionStatus.AwaitingApproval))
                    .Select(a => a.LeadId!)
                    .ToHashSetAsync(stoppingToken);

                // Process only leads without pending actions
                foreach (var lead in leads.Where(l => !leadsWithPendingActions.Contains(l.Id)))
                {
                    await automationService.QueueActionAsync(
                        automation.CampaignId,
                        AutomationActionType.FollowUp,
                        leadId: lead.Id,
                        requiresApproval: automation.Mode == AutomationMode.Assisted,
                        inputData: new { followUpNumber = lead.FollowUpCount + 1 }
                    );

                    _logger.LogInformation(
                        "Scheduled follow-up #{Count} for lead {LeadId} in campaign {CampaignId}",
                        lead.FollowUpCount + 1, lead.Id, automation.CampaignId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to schedule follow-ups for campaign {CampaignId}", automation.CampaignId);
            }
        }
    }

    /// <summary>
    /// Process auto-scraping for campaigns with it enabled
    /// </summary>
    private async Task ProcessScrapingQueueAsync(CancellationToken stoppingToken)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Get campaigns with auto-scrape enabled that need scraping
        var automations = await db.CampaignAutomations
            .Where(a => a.AutoScrapeEnabled && !a.IsPaused)
            .ToListAsync(stoppingToken);

        foreach (var automation in automations)
        {
            if (stoppingToken.IsCancellationRequested) break;

            bool shouldScrape = automation.ScrapeFrequency switch
            {
                ScrapeFrequency.Hourly => automation.LastScrapeAt == null ||
                    (DateTime.UtcNow - automation.LastScrapeAt.Value).TotalHours >= 1,
                ScrapeFrequency.Daily => automation.LastScrapeAt == null ||
                    (DateTime.UtcNow - automation.LastScrapeAt.Value).TotalDays >= 1,
                ScrapeFrequency.Weekly => automation.LastScrapeAt == null ||
                    (DateTime.UtcNow - automation.LastScrapeAt.Value).TotalDays >= 7,
                _ => false
            };

            if (shouldScrape)
            {
                // Queue scrape action
                var action = new AutomationAction
                {
                    CampaignId = automation.CampaignId,
                    Type = AutomationActionType.Scrape,
                    Status = AutomationActionStatus.Pending,
                    InputData = automation.ScrapeCriteria
                };

                db.AutomationActions.Add(action);
                automation.LastScrapeAt = DateTime.UtcNow;

                _logger.LogInformation(
                    "Queued scrape action for campaign {CampaignId}",
                    automation.CampaignId);
            }
        }

        await db.SaveChangesAsync(stoppingToken);
    }

    /// <summary>
    /// Check and reset hourly/daily counters
    /// </summary>
    private async Task CheckAndResetCountersAsync()
    {
        var now = DateTime.UtcNow;

        // Check hourly reset
        if (now.Hour != _lastHourlyReset.Hour || (now - _lastHourlyReset).TotalHours >= 1)
        {
            using var scope = _services.CreateScope();
            var automationService = scope.ServiceProvider.GetRequiredService<AutomationService>();
            await automationService.ResetHourlyCountersAsync();
            _lastHourlyReset = now;
            _logger.LogDebug("Reset hourly email counters");
        }

        // Check daily reset (at midnight UTC)
        if (now.Date > _lastDailyReset.Date)
        {
            using var scope = _services.CreateScope();
            var automationService = scope.ServiceProvider.GetRequiredService<AutomationService>();
            await automationService.ResetDailyCountersAsync();
            _lastDailyReset = now;
            _logger.LogInformation("Reset daily email counters");
        }
    }

    /// <summary>
    /// Send real-time notifications when actions are executed
    /// </summary>
    private async Task NotifyActionExecutedAsync(string campaignId, AutomationAction action)
    {
        try
        {
            // Notify automation hub (use campaign: prefix for consistency)
            await _automationHub.Clients.Group($"campaign:{campaignId}").SendAsync(
                "ActionExecuted",
                new
                {
                    actionId = action.Id,
                    campaignId,
                    type = action.Type.ToString(),
                    status = action.Status.ToString(),
                    leadId = action.LeadId,
                    completedAt = action.CompletedAt
                });

            // Also notify dashboard for activity feed
            await _dashboardHub.Clients.All.SendAsync(
                "AutomationActivity",
                new
                {
                    type = "automation",
                    action = action.Type.ToString(),
                    status = action.Status.ToString(),
                    campaignId,
                    timestamp = DateTime.UtcNow
                });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send automation notification");
        }
    }
}
