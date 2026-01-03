using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text.RegularExpressions;
using DevApi.Data;

namespace DevApi.Hubs;

/// <summary>
/// Main SignalR hub for real-time dashboard updates
/// </summary>
[Authorize]
public class DashboardHub : Hub
{
    private readonly ILogger<DashboardHub> _logger;
    private readonly AppDbContext _db;

    // Validation pattern for IDs (alphanumeric, hyphens, underscores, max 50 chars)
    private static readonly Regex ValidIdPattern = new(@"^[a-zA-Z0-9_-]{1,50}$", RegexOptions.Compiled);

    public DashboardHub(ILogger<DashboardHub> logger, AppDbContext db)
    {
        _logger = logger;
        _db = db;
    }

    private string? GetUserId() => Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    private string? GetAppId() => Context.User?.FindFirst("appId")?.Value;
    private bool IsSuperAdmin() => Context.User?.FindFirst(ClaimTypes.Role)?.Value == "super_admin";

    private static bool IsValidId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && ValidIdPattern.IsMatch(id);

    public override async Task OnConnectedAsync()
    {
        var userId = GetUserId();
        var appId = GetAppId();

        if (!string.IsNullOrEmpty(appId) && IsValidId(appId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"app:{appId}");
        }

        if (!string.IsNullOrEmpty(userId) && IsValidId(userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{userId}");
        }

        _logger.LogInformation("Client connected: {ConnectionId}, User: {UserId}, App: {AppId}",
            Context.ConnectionId, userId, appId);

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _logger.LogInformation("Client disconnected: {ConnectionId}", Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>
    /// Subscribe to specific campaign updates - validates user has access
    /// </summary>
    public async Task SubscribeToCampaign(string campaignId)
    {
        // Input validation
        if (!IsValidId(campaignId))
        {
            _logger.LogWarning("Invalid campaignId format: {CampaignId}", campaignId);
            throw new HubException("Invalid campaign ID format");
        }

        // Authorization check - verify user has access to this campaign
        var appId = GetAppId();
        var isSuperAdmin = IsSuperAdmin();

        if (!isSuperAdmin && !string.IsNullOrEmpty(appId))
        {
            var hasAccess = await _db.Campaigns
                .AnyAsync(c => c.Id == campaignId && c.AppId == appId);

            if (!hasAccess)
            {
                _logger.LogWarning("Unauthorized campaign subscription attempt: {UserId} -> {CampaignId}",
                    GetUserId(), campaignId);
                throw new HubException("Access denied to this campaign");
            }
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, $"campaign:{campaignId}");
        _logger.LogDebug("Client {ConnectionId} subscribed to campaign {CampaignId}",
            Context.ConnectionId, campaignId);
    }

    /// <summary>
    /// Unsubscribe from campaign updates
    /// </summary>
    public async Task UnsubscribeFromCampaign(string campaignId)
    {
        if (!IsValidId(campaignId)) return;
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"campaign:{campaignId}");
    }

    /// <summary>
    /// Subscribe to lead updates - validates user has access
    /// </summary>
    public async Task SubscribeToLead(string leadId)
    {
        // Input validation
        if (!IsValidId(leadId))
        {
            _logger.LogWarning("Invalid leadId format: {LeadId}", leadId);
            throw new HubException("Invalid lead ID format");
        }

        // Authorization check
        var appId = GetAppId();
        var isSuperAdmin = IsSuperAdmin();

        if (!isSuperAdmin && !string.IsNullOrEmpty(appId))
        {
            // Leads are linked to campaigns, check through campaign's AppId
            var hasAccess = await _db.Leads
                .Include(l => l.Campaign)
                .AnyAsync(l => l.Id == leadId && l.Campaign != null && l.Campaign.AppId == appId);

            if (!hasAccess)
            {
                _logger.LogWarning("Unauthorized lead subscription attempt: {UserId} -> {LeadId}",
                    GetUserId(), leadId);
                throw new HubException("Access denied to this lead");
            }
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, $"lead:{leadId}");
    }

    /// <summary>
    /// Unsubscribe from lead updates
    /// </summary>
    public async Task UnsubscribeFromLead(string leadId)
    {
        if (!IsValidId(leadId)) return;
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"lead:{leadId}");
    }
}

/// <summary>
/// SignalR hub for bot chat real-time messages
/// </summary>
[Authorize]
public class BotChatHub : Hub
{
    private readonly ILogger<BotChatHub> _logger;
    private readonly AppDbContext _db;

    // Validation pattern for IDs (alphanumeric, hyphens, underscores, max 50 chars)
    private static readonly Regex ValidIdPattern = new(@"^[a-zA-Z0-9_-]{1,50}$", RegexOptions.Compiled);

    public BotChatHub(ILogger<BotChatHub> logger, AppDbContext db)
    {
        _logger = logger;
        _db = db;
    }

    private string? GetUserId() => Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    private string? GetAppId() => Context.User?.FindFirst("appId")?.Value;

    private static bool IsValidId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && ValidIdPattern.IsMatch(id);

    public override async Task OnConnectedAsync()
    {
        var userId = GetUserId();

        if (!string.IsNullOrEmpty(userId) && IsValidId(userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"chat:{userId}");
        }

        _logger.LogInformation("Chat client connected: {ConnectionId}, User: {UserId}",
            Context.ConnectionId, userId);

        await base.OnConnectedAsync();
    }

    /// <summary>
    /// Join a specific conversation - validates user has access
    /// </summary>
    public async Task JoinConversation(string conversationId)
    {
        // Input validation
        if (!IsValidId(conversationId))
        {
            _logger.LogWarning("Invalid conversationId format: {ConversationId}", conversationId);
            throw new HubException("Invalid conversation ID format");
        }

        // Authorization check - verify user owns or has access to this conversation
        var userId = GetUserId();
        if (!string.IsNullOrEmpty(userId))
        {
            var hasAccess = await _db.BotConversations
                .AnyAsync(c => c.Id == conversationId && c.UserId == userId);

            if (!hasAccess)
            {
                _logger.LogWarning("Unauthorized conversation join attempt: {UserId} -> {ConversationId}",
                    userId, conversationId);
                throw new HubException("Access denied to this conversation");
            }
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, $"conversation:{conversationId}");
        _logger.LogDebug("Client {ConnectionId} joined conversation {ConversationId}",
            Context.ConnectionId, conversationId);
    }

    /// <summary>
    /// Leave a conversation
    /// </summary>
    public async Task LeaveConversation(string conversationId)
    {
        if (!IsValidId(conversationId)) return;
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"conversation:{conversationId}");
    }

    /// <summary>
    /// Notify typing status - with input validation
    /// </summary>
    public async Task SendTyping(string conversationId, bool isTyping)
    {
        // Input validation
        if (!IsValidId(conversationId))
        {
            return; // Silently ignore invalid input for typing events
        }

        var userId = GetUserId();
        if (!string.IsNullOrEmpty(userId))
        {
            await Clients.OthersInGroup($"conversation:{conversationId}")
                .SendAsync("UserTyping", userId, isTyping);
        }
    }
}

/// <summary>
/// SignalR hub for automation task updates
/// </summary>
[Authorize]
public class AutomationHub : Hub
{
    private readonly ILogger<AutomationHub> _logger;
    private readonly AppDbContext _db;

    // Validation pattern for IDs (alphanumeric, hyphens, underscores, max 50 chars)
    private static readonly Regex ValidIdPattern = new(@"^[a-zA-Z0-9_-]{1,50}$", RegexOptions.Compiled);

    public AutomationHub(ILogger<AutomationHub> logger, AppDbContext db)
    {
        _logger = logger;
        _db = db;
    }

    private string? GetUserId() => Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    private string? GetAppId() => Context.User?.FindFirst("appId")?.Value;
    private bool IsSuperAdmin() => Context.User?.FindFirst(ClaimTypes.Role)?.Value == "super_admin";

    private static bool IsValidId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && ValidIdPattern.IsMatch(id);

    public override async Task OnConnectedAsync()
    {
        var appId = GetAppId();

        if (!string.IsNullOrEmpty(appId) && IsValidId(appId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"automation:{appId}");
        }

        _logger.LogInformation("Automation client connected: {ConnectionId}, App: {AppId}",
            Context.ConnectionId, appId);

        await base.OnConnectedAsync();
    }

    /// <summary>
    /// Subscribe to specific task updates - validates user has access
    /// </summary>
    public async Task SubscribeToTask(string taskId)
    {
        // Input validation
        if (!IsValidId(taskId))
        {
            _logger.LogWarning("Invalid taskId format: {TaskId}", taskId);
            throw new HubException("Invalid task ID format");
        }

        // Authorization check
        var appId = GetAppId();
        var isSuperAdmin = IsSuperAdmin();

        if (!isSuperAdmin && !string.IsNullOrEmpty(appId))
        {
            // CampaignAutomations are linked to campaigns, check through campaign's AppId
            var hasAccess = await _db.CampaignAutomations
                .Include(a => a.Campaign)
                .AnyAsync(a => a.Id == taskId && a.Campaign != null && a.Campaign.AppId == appId);

            if (!hasAccess)
            {
                _logger.LogWarning("Unauthorized task subscription attempt: {UserId} -> {TaskId}",
                    GetUserId(), taskId);
                throw new HubException("Access denied to this task");
            }
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, $"task:{taskId}");
    }

    /// <summary>
    /// Unsubscribe from task updates
    /// </summary>
    public async Task UnsubscribeFromTask(string taskId)
    {
        if (!IsValidId(taskId)) return;
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"task:{taskId}");
    }
}
