using Microsoft.AspNetCore.SignalR;
using DevApi.Hubs;

namespace DevApi.Services;

/// <summary>
/// Service for broadcasting real-time notifications via SignalR
/// </summary>
public class NotificationService
{
    private readonly IHubContext<DashboardHub> _dashboardHub;
    private readonly IHubContext<BotChatHub> _chatHub;
    private readonly IHubContext<AutomationHub> _automationHub;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(
        IHubContext<DashboardHub> dashboardHub,
        IHubContext<BotChatHub> chatHub,
        IHubContext<AutomationHub> automationHub,
        ILogger<NotificationService> logger)
    {
        _dashboardHub = dashboardHub;
        _chatHub = chatHub;
        _automationHub = automationHub;
        _logger = logger;
    }

    #region Dashboard Notifications

    /// <summary>
    /// Notify all app users of a stats update
    /// </summary>
    public async Task NotifyStatsUpdateAsync(string appId, object stats)
    {
        await _dashboardHub.Clients.Group($"app:{appId}")
            .SendAsync("StatsUpdated", stats);
        _logger.LogDebug("Stats update sent to app {AppId}", appId);
    }

    /// <summary>
    /// Notify of a new lead
    /// </summary>
    public async Task NotifyNewLeadAsync(string appId, string campaignId, object lead)
    {
        await _dashboardHub.Clients.Group($"app:{appId}")
            .SendAsync("NewLead", lead);

        await _dashboardHub.Clients.Group($"campaign:{campaignId}")
            .SendAsync("LeadAdded", lead);

        _logger.LogDebug("New lead notification sent for campaign {CampaignId}", campaignId);
    }

    /// <summary>
    /// Notify of lead status change
    /// </summary>
    public async Task NotifyLeadUpdatedAsync(string appId, string leadId, object lead)
    {
        await _dashboardHub.Clients.Group($"app:{appId}")
            .SendAsync("LeadUpdated", lead);

        await _dashboardHub.Clients.Group($"lead:{leadId}")
            .SendAsync("LeadChanged", lead);

        _logger.LogDebug("Lead {LeadId} update notification sent", leadId);
    }

    /// <summary>
    /// Notify of campaign status change
    /// </summary>
    public async Task NotifyCampaignUpdatedAsync(string appId, string campaignId, object campaign)
    {
        await _dashboardHub.Clients.Group($"app:{appId}")
            .SendAsync("CampaignUpdated", campaign);

        await _dashboardHub.Clients.Group($"campaign:{campaignId}")
            .SendAsync("CampaignChanged", campaign);

        _logger.LogDebug("Campaign {CampaignId} update notification sent", campaignId);
    }

    /// <summary>
    /// Notify of email sent
    /// </summary>
    public async Task NotifyEmailSentAsync(string appId, object emailEvent)
    {
        await _dashboardHub.Clients.Group($"app:{appId}")
            .SendAsync("EmailSent", emailEvent);
    }

    /// <summary>
    /// Notify of email event (opened, clicked, replied, bounced)
    /// </summary>
    public async Task NotifyEmailEventAsync(string appId, string eventType, object emailEvent)
    {
        await _dashboardHub.Clients.Group($"app:{appId}")
            .SendAsync("EmailEvent", new { type = eventType, data = emailEvent });
    }

    /// <summary>
    /// Notify of agent activity
    /// </summary>
    public async Task NotifyAgentActivityAsync(string appId, string personaId, object activity)
    {
        await _dashboardHub.Clients.Group($"app:{appId}")
            .SendAsync("AgentActivity", new { personaId, activity });
    }

    /// <summary>
    /// Send a toast notification to specific user
    /// </summary>
    public async Task SendToastAsync(string userId, string type, string title, string message)
    {
        await _dashboardHub.Clients.Group($"user:{userId}")
            .SendAsync("Toast", new { type, title, message, timestamp = DateTime.UtcNow });
    }

    /// <summary>
    /// Send alert to all app users
    /// </summary>
    public async Task SendAppAlertAsync(string appId, string type, string title, string message)
    {
        await _dashboardHub.Clients.Group($"app:{appId}")
            .SendAsync("Alert", new { type, title, message, timestamp = DateTime.UtcNow });
    }

    #endregion

    #region Chat Notifications

    /// <summary>
    /// Send chat message to conversation
    /// </summary>
    public async Task SendChatMessageAsync(string conversationId, object message)
    {
        await _chatHub.Clients.Group($"conversation:{conversationId}")
            .SendAsync("NewMessage", message);
        _logger.LogDebug("Chat message sent to conversation {ConversationId}", conversationId);
    }

    /// <summary>
    /// Stream chat response token by token
    /// </summary>
    public async Task StreamChatTokenAsync(string conversationId, string messageId, string token, bool isComplete)
    {
        await _chatHub.Clients.Group($"conversation:{conversationId}")
            .SendAsync("ChatToken", new { messageId, token, isComplete, timestamp = DateTime.UtcNow });
    }

    /// <summary>
    /// Notify typing status in conversation
    /// </summary>
    public async Task NotifyTypingAsync(string conversationId, string userId, bool isTyping)
    {
        await _chatHub.Clients.Group($"conversation:{conversationId}")
            .SendAsync("TypingStatus", new { userId, isTyping });
    }

    /// <summary>
    /// Notify conversation list update
    /// </summary>
    public async Task NotifyConversationUpdatedAsync(string userId, object conversation)
    {
        await _chatHub.Clients.Group($"chat:{userId}")
            .SendAsync("ConversationUpdated", conversation);
    }

    #endregion

    #region Automation Notifications

    /// <summary>
    /// Notify task started
    /// </summary>
    public async Task NotifyTaskStartedAsync(string appId, string taskId, object task)
    {
        await _automationHub.Clients.Group($"automation:{appId}")
            .SendAsync("TaskStarted", task);

        await _automationHub.Clients.Group($"task:{taskId}")
            .SendAsync("Started", task);

        _logger.LogDebug("Task {TaskId} started notification sent", taskId);
    }

    /// <summary>
    /// Notify task progress
    /// </summary>
    public async Task NotifyTaskProgressAsync(string appId, string taskId, int progress, string? message = null)
    {
        var update = new { taskId, progress, message, timestamp = DateTime.UtcNow };

        await _automationHub.Clients.Group($"automation:{appId}")
            .SendAsync("TaskProgress", update);

        await _automationHub.Clients.Group($"task:{taskId}")
            .SendAsync("Progress", update);
    }

    /// <summary>
    /// Notify task completed
    /// </summary>
    public async Task NotifyTaskCompletedAsync(string appId, string taskId, object result)
    {
        await _automationHub.Clients.Group($"automation:{appId}")
            .SendAsync("TaskCompleted", new { taskId, result, timestamp = DateTime.UtcNow });

        await _automationHub.Clients.Group($"task:{taskId}")
            .SendAsync("Completed", result);

        _logger.LogDebug("Task {TaskId} completed notification sent", taskId);
    }

    /// <summary>
    /// Notify task failed
    /// </summary>
    public async Task NotifyTaskFailedAsync(string appId, string taskId, string error)
    {
        await _automationHub.Clients.Group($"automation:{appId}")
            .SendAsync("TaskFailed", new { taskId, error, timestamp = DateTime.UtcNow });

        await _automationHub.Clients.Group($"task:{taskId}")
            .SendAsync("Failed", new { error });

        _logger.LogWarning("Task {TaskId} failed: {Error}", taskId, error);
    }

    /// <summary>
    /// Notify browser session update
    /// </summary>
    public async Task NotifyBrowserSessionAsync(string appId, string sessionId, string status, string? screenshot = null)
    {
        await _automationHub.Clients.Group($"automation:{appId}")
            .SendAsync("BrowserSession", new { sessionId, status, screenshot, timestamp = DateTime.UtcNow });
    }

    /// <summary>
    /// Notify queue status
    /// </summary>
    public async Task NotifyQueueStatusAsync(string appId, object queueStats)
    {
        await _automationHub.Clients.Group($"automation:{appId}")
            .SendAsync("QueueStatus", queueStats);
    }

    #endregion
}
