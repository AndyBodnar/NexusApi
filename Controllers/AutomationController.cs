using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.Models;
using DevApi.Services;

namespace DevApi.Controllers;

[ApiController]
[Route("api/automation")]
[Authorize]
public class AutomationController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AutomationService _automation;
    private readonly ILogger<AutomationController> _logger;

    public AutomationController(AppDbContext db, AutomationService automation, ILogger<AutomationController> logger)
    {
        _db = db;
        _automation = automation;
        _logger = logger;
    }

    #region Automation Configuration

    /// <summary>
    /// Get automation configuration for a campaign
    /// </summary>
    [HttpGet("campaigns/{campaignId}")]
    public async Task<IActionResult> GetAutomation(string campaignId)
    {
        var automation = await _db.CampaignAutomations
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.CampaignId == campaignId);

        if (automation == null)
        {
            return Ok(new CampaignAutomationDto
            {
                CampaignId = campaignId,
                Mode = AutomationMode.Manual,
                Exists = false
            });
        }

        return Ok(MapToDto(automation));
    }

    /// <summary>
    /// Create or update automation configuration
    /// </summary>
    [HttpPut("campaigns/{campaignId}")]
    public async Task<IActionResult> UpdateAutomation(string campaignId, [FromBody] UpdateAutomationRequest request)
    {
        var automation = await _automation.UpdateAutomationAsync(campaignId, a =>
        {
            if (request.Mode.HasValue) a.Mode = request.Mode.Value;
            if (request.DailyEmailLimit.HasValue) a.DailyEmailLimit = request.DailyEmailLimit.Value;
            if (request.HourlyEmailLimit.HasValue) a.HourlyEmailLimit = request.HourlyEmailLimit.Value;
            if (request.SendingStartHour.HasValue) a.SendingStartHour = request.SendingStartHour.Value;
            if (request.SendingEndHour.HasValue) a.SendingEndHour = request.SendingEndHour.Value;
            if (request.Timezone != null) a.Timezone = request.Timezone;
            if (request.ActiveDays != null) a.ActiveDays = System.Text.Json.JsonSerializer.Serialize(request.ActiveDays);
            if (request.CooldownMinutes.HasValue) a.CooldownMinutes = request.CooldownMinutes.Value;
            if (request.FollowUpDays.HasValue) a.FollowUpDays = request.FollowUpDays.Value;
            if (request.MaxFollowUps.HasValue) a.MaxFollowUps = request.MaxFollowUps.Value;
            if (request.QualificationThreshold.HasValue) a.QualificationThreshold = request.QualificationThreshold.Value;
            if (request.RejectionThreshold.HasValue) a.RejectionThreshold = request.RejectionThreshold.Value;
            if (request.AutoScrapeEnabled.HasValue) a.AutoScrapeEnabled = request.AutoScrapeEnabled.Value;
            if (request.ScrapeSources != null) a.ScrapeSources = System.Text.Json.JsonSerializer.Serialize(request.ScrapeSources);
            if (request.ScrapeFrequency.HasValue) a.ScrapeFrequency = request.ScrapeFrequency.Value;
            if (request.MaxLeadsPerScrape.HasValue) a.MaxLeadsPerScrape = request.MaxLeadsPerScrape.Value;
            if (request.ScrapeCriteria != null) a.ScrapeCriteria = System.Text.Json.JsonSerializer.Serialize(request.ScrapeCriteria);
            if (request.RampUpEnabled.HasValue) a.RampUpEnabled = request.RampUpEnabled.Value;
            if (request.RampUpStartLimit.HasValue) a.RampUpStartLimit = request.RampUpStartLimit.Value;
            if (request.RampUpIncreasePerDay.HasValue) a.RampUpIncreasePerDay = request.RampUpIncreasePerDay.Value;
        });

        return Ok(MapToDto(automation));
    }

    /// <summary>
    /// Set automation mode (Manual/Assisted/Autopilot)
    /// </summary>
    [HttpPost("campaigns/{campaignId}/mode")]
    public async Task<IActionResult> SetMode(string campaignId, [FromBody] SetModeRequest request)
    {
        var automation = await _automation.SetModeAsync(campaignId, request.Mode);
        return Ok(MapToDto(automation));
    }

    /// <summary>
    /// Pause automation
    /// </summary>
    [HttpPost("campaigns/{campaignId}/pause")]
    public async Task<IActionResult> Pause(string campaignId, [FromBody] PauseRequest? request = null)
    {
        var userId = User.FindFirst("sub")?.Value ?? "unknown";
        var automation = await _automation.SetPausedAsync(campaignId, true, userId, request?.Reason);
        return Ok(MapToDto(automation));
    }

    /// <summary>
    /// Resume automation
    /// </summary>
    [HttpPost("campaigns/{campaignId}/resume")]
    public async Task<IActionResult> Resume(string campaignId)
    {
        var automation = await _automation.SetPausedAsync(campaignId, false);
        return Ok(MapToDto(automation));
    }

    /// <summary>
    /// Get automation statistics
    /// </summary>
    [HttpGet("campaigns/{campaignId}/stats")]
    public async Task<IActionResult> GetStats(string campaignId)
    {
        var stats = await _automation.GetStatsAsync(campaignId);
        return Ok(stats);
    }

    #endregion

    #region Actions

    /// <summary>
    /// Get pending actions for a campaign
    /// </summary>
    [HttpGet("campaigns/{campaignId}/actions")]
    public async Task<IActionResult> GetActions(
        string campaignId,
        [FromQuery] AutomationActionStatus? status = null,
        [FromQuery] AutomationActionType? type = null,
        [FromQuery] int limit = 50,
        [FromQuery] int offset = 0)
    {
        var query = _db.AutomationActions
            .AsNoTracking()
            .Where(a => a.CampaignId == campaignId);

        if (status.HasValue)
            query = query.Where(a => a.Status == status.Value);
        if (type.HasValue)
            query = query.Where(a => a.Type == type.Value);

        var total = await query.CountAsync();
        var actions = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip(offset)
            .Take(limit)
            .Select(a => new AutomationActionDto
            {
                Id = a.Id,
                CampaignId = a.CampaignId,
                Type = a.Type,
                Status = a.Status,
                LeadId = a.LeadId,
                PersonaId = a.PersonaId,
                TemplateId = a.TemplateId,
                GeneratedContent = a.GeneratedContent,
                AiReasoning = a.AiReasoning,
                RequiresApproval = a.RequiresApproval,
                FollowUpNumber = a.FollowUpNumber,
                ScheduledAt = a.ScheduledAt,
                StartedAt = a.StartedAt,
                CompletedAt = a.CompletedAt,
                Error = a.Error,
                RetryCount = a.RetryCount,
                CreatedAt = a.CreatedAt
            })
            .ToListAsync();

        return Ok(new { total, actions });
    }

    /// <summary>
    /// Get actions awaiting approval (Assisted mode)
    /// </summary>
    [HttpGet("campaigns/{campaignId}/actions/pending-approval")]
    public async Task<IActionResult> GetPendingApproval(string campaignId)
    {
        var actions = await _automation.GetActionsAwaitingApprovalAsync(campaignId);
        return Ok(actions.Select(MapActionToDto));
    }

    /// <summary>
    /// Queue a new action
    /// </summary>
    [HttpPost("campaigns/{campaignId}/actions")]
    public async Task<IActionResult> QueueAction(string campaignId, [FromBody] QueueActionRequest request)
    {
        var automation = await _db.CampaignAutomations
            .FirstOrDefaultAsync(a => a.CampaignId == campaignId);

        var requiresApproval = automation?.Mode == AutomationMode.Assisted;

        var action = await _automation.QueueActionAsync(
            campaignId,
            request.Type,
            request.LeadId,
            request.PersonaId,
            request.TemplateId,
            request.InputData,
            request.ScheduledAt,
            requiresApproval);

        return CreatedAtAction(nameof(GetAction), new { actionId = action.Id }, MapActionToDto(action));
    }

    /// <summary>
    /// Get a specific action
    /// </summary>
    [HttpGet("actions/{actionId}")]
    public async Task<IActionResult> GetAction(string actionId)
    {
        var action = await _db.AutomationActions.FindAsync(actionId);
        if (action == null) return NotFound();

        return Ok(MapActionToDto(action));
    }

    /// <summary>
    /// Approve an action (Assisted mode)
    /// </summary>
    [HttpPost("actions/{actionId}/approve")]
    public async Task<IActionResult> ApproveAction(string actionId, [FromBody] ApproveActionRequest? request = null)
    {
        var userId = User.FindFirst("sub")?.Value ?? "unknown";
        var action = await _automation.ApproveActionAsync(actionId, userId, request?.ModifiedContent);

        if (action == null)
            return NotFound(new { error = "Action not found or not awaiting approval" });

        return Ok(MapActionToDto(action));
    }

    /// <summary>
    /// Reject an action (Assisted mode)
    /// </summary>
    [HttpPost("actions/{actionId}/reject")]
    public async Task<IActionResult> RejectAction(string actionId, [FromBody] RejectActionRequest? request = null)
    {
        var userId = User.FindFirst("sub")?.Value ?? "unknown";
        var action = await _automation.RejectActionAsync(actionId, userId, request?.Reason);

        if (action == null)
            return NotFound(new { error = "Action not found or not awaiting approval" });

        return Ok(MapActionToDto(action));
    }

    /// <summary>
    /// Cancel all pending actions for a campaign
    /// </summary>
    [HttpPost("campaigns/{campaignId}/actions/cancel-all")]
    public async Task<IActionResult> CancelPendingActions(string campaignId)
    {
        var count = await _automation.CancelPendingActionsAsync(campaignId);
        return Ok(new { cancelled = count });
    }

    /// <summary>
    /// Execute next pending action (for testing/manual trigger)
    /// </summary>
    [HttpPost("campaigns/{campaignId}/execute-next")]
    [Authorize(Roles = "super_admin")]
    public async Task<IActionResult> ExecuteNextAction(string campaignId)
    {
        var action = await _automation.ExecuteNextActionAsync(campaignId);

        if (action == null)
            return Ok(new { executed = false, reason = "No pending actions or automation paused/disabled" });

        return Ok(new { executed = true, action = MapActionToDto(action) });
    }

    #endregion

    #region Bulk Operations

    /// <summary>
    /// Queue emails for all uncontacted leads in a campaign
    /// </summary>
    [HttpPost("campaigns/{campaignId}/queue-all-leads")]
    public async Task<IActionResult> QueueAllLeads(string campaignId, [FromBody] QueueAllLeadsRequest? request = null)
    {
        var campaign = await _db.Campaigns
            .Include(c => c.Leads)
            .FirstOrDefaultAsync(c => c.Id == campaignId);

        if (campaign == null)
            return NotFound(new { error = "Campaign not found" });

        var automation = await _db.CampaignAutomations
            .FirstOrDefaultAsync(a => a.CampaignId == campaignId);

        var requiresApproval = automation?.Mode == AutomationMode.Assisted;

        var uncontactedLeads = campaign.Leads
            .Where(l => l.Status == "new" || l.Status == "researched")
            .Take(request?.Limit ?? 100)
            .ToList();

        var queued = 0;
        foreach (var lead in uncontactedLeads)
        {
            await _automation.QueueActionAsync(
                campaignId,
                AutomationActionType.Email,
                lead.Id,
                request?.PersonaId,
                request?.TemplateId,
                new { context = request?.Context ?? "Sales outreach" },
                requiresApproval: requiresApproval);
            queued++;
        }

        return Ok(new { queued, total = uncontactedLeads.Count });
    }

    /// <summary>
    /// Queue follow-ups for leads that haven't responded
    /// </summary>
    [HttpPost("campaigns/{campaignId}/queue-followups")]
    public async Task<IActionResult> QueueFollowUps(string campaignId)
    {
        var automation = await _db.CampaignAutomations
            .FirstOrDefaultAsync(a => a.CampaignId == campaignId);

        if (automation == null)
            return NotFound(new { error = "Automation not configured" });

        var followUpThreshold = DateTime.UtcNow.AddDays(-automation.FollowUpDays);

        var leadsNeedingFollowUp = await _db.Leads
            .AsNoTracking()
            .Where(l => l.CampaignId == campaignId &&
                       l.Status == "contacted" &&
                       l.FollowUpCount < automation.MaxFollowUps &&
                       l.LastContactedAt < followUpThreshold)
            .ToListAsync();

        var requiresApproval = automation.Mode == AutomationMode.Assisted;
        var queued = 0;

        foreach (var lead in leadsNeedingFollowUp)
        {
            await _automation.QueueActionAsync(
                campaignId,
                AutomationActionType.FollowUp,
                lead.Id,
                requiresApproval: requiresApproval);
            queued++;
        }

        return Ok(new { queued, eligibleLeads = leadsNeedingFollowUp.Count });
    }

    /// <summary>
    /// Score all unscored leads
    /// </summary>
    [HttpPost("campaigns/{campaignId}/score-leads")]
    public async Task<IActionResult> ScoreLeads(string campaignId)
    {
        var unscoredLeads = await _db.Leads
            .AsNoTracking()
            .Where(l => l.CampaignId == campaignId && l.Score == 0)
            .ToListAsync();

        var queued = 0;
        foreach (var lead in unscoredLeads)
        {
            await _automation.QueueActionAsync(
                campaignId,
                AutomationActionType.Score,
                lead.Id);
            queued++;
        }

        return Ok(new { queued, totalUnscored = unscoredLeads.Count });
    }

    #endregion

    #region All Campaigns Overview

    /// <summary>
    /// Get automation status for all campaigns
    /// </summary>
    [HttpGet("overview")]
    public async Task<IActionResult> GetOverview()
    {
        var automations = await _db.CampaignAutomations
            .AsNoTracking()
            .Include(a => a.Campaign)
            .ToListAsync();

        var overview = automations.Select(a => new
        {
            campaignId = a.CampaignId,
            campaignName = a.Campaign?.Name ?? "Unknown",
            mode = a.Mode,
            isPaused = a.IsPaused,
            emailsSentToday = a.EmailsSentToday,
            dailyLimit = a.DailyEmailLimit,
            lastEmailSentAt = a.LastEmailSentAt
        }).ToList();

        return Ok(overview);
    }

    #endregion

    #region Helpers

    private static CampaignAutomationDto MapToDto(CampaignAutomation automation) => new()
    {
        Id = automation.Id,
        CampaignId = automation.CampaignId,
        Mode = automation.Mode,
        Exists = true,
        DailyEmailLimit = automation.DailyEmailLimit,
        HourlyEmailLimit = automation.HourlyEmailLimit,
        SendingStartHour = automation.SendingStartHour,
        SendingEndHour = automation.SendingEndHour,
        Timezone = automation.Timezone,
        ActiveDays = System.Text.Json.JsonSerializer.Deserialize<List<string>>(automation.ActiveDays) ?? new(),
        CooldownMinutes = automation.CooldownMinutes,
        FollowUpDays = automation.FollowUpDays,
        MaxFollowUps = automation.MaxFollowUps,
        QualificationThreshold = automation.QualificationThreshold,
        RejectionThreshold = automation.RejectionThreshold,
        AutoScrapeEnabled = automation.AutoScrapeEnabled,
        ScrapeSources = System.Text.Json.JsonSerializer.Deserialize<List<string>>(automation.ScrapeSources) ?? new(),
        ScrapeFrequency = automation.ScrapeFrequency,
        MaxLeadsPerScrape = automation.MaxLeadsPerScrape,
        IsPaused = automation.IsPaused,
        PausedAt = automation.PausedAt,
        PausedBy = automation.PausedBy,
        PauseReason = automation.PauseReason,
        RampUpEnabled = automation.RampUpEnabled,
        RampUpStartLimit = automation.RampUpStartLimit,
        RampUpIncreasePerDay = automation.RampUpIncreasePerDay,
        EmailsSentToday = automation.EmailsSentToday,
        EmailsSentThisHour = automation.EmailsSentThisHour,
        LastEmailSentAt = automation.LastEmailSentAt,
        LastScrapeAt = automation.LastScrapeAt,
        NextScheduledAction = automation.NextScheduledAction,
        CreatedAt = automation.CreatedAt,
        UpdatedAt = automation.UpdatedAt
    };

    private static AutomationActionDto MapActionToDto(AutomationAction action) => new()
    {
        Id = action.Id,
        CampaignId = action.CampaignId,
        Type = action.Type,
        Status = action.Status,
        LeadId = action.LeadId,
        PersonaId = action.PersonaId,
        TemplateId = action.TemplateId,
        GeneratedContent = action.GeneratedContent,
        AiReasoning = action.AiReasoning,
        RequiresApproval = action.RequiresApproval,
        ApprovedBy = action.ApprovedBy,
        ApprovedAt = action.ApprovedAt,
        RejectionReason = action.RejectionReason,
        FollowUpNumber = action.FollowUpNumber,
        ScheduledAt = action.ScheduledAt,
        StartedAt = action.StartedAt,
        CompletedAt = action.CompletedAt,
        Error = action.Error,
        RetryCount = action.RetryCount,
        CreatedAt = action.CreatedAt
    };

    #endregion
}

#region DTOs

public class CampaignAutomationDto
{
    public string Id { get; set; } = "";
    public string CampaignId { get; set; } = "";
    public AutomationMode Mode { get; set; }
    public bool Exists { get; set; } = true;
    public int DailyEmailLimit { get; set; }
    public int HourlyEmailLimit { get; set; }
    public int SendingStartHour { get; set; }
    public int SendingEndHour { get; set; }
    public string Timezone { get; set; } = "";
    public List<string> ActiveDays { get; set; } = new();
    public int CooldownMinutes { get; set; }
    public int FollowUpDays { get; set; }
    public int MaxFollowUps { get; set; }
    public int QualificationThreshold { get; set; }
    public int RejectionThreshold { get; set; }
    public bool AutoScrapeEnabled { get; set; }
    public List<string> ScrapeSources { get; set; } = new();
    public ScrapeFrequency ScrapeFrequency { get; set; }
    public int MaxLeadsPerScrape { get; set; }
    public bool IsPaused { get; set; }
    public DateTime? PausedAt { get; set; }
    public string? PausedBy { get; set; }
    public string? PauseReason { get; set; }
    public bool RampUpEnabled { get; set; }
    public int RampUpStartLimit { get; set; }
    public int RampUpIncreasePerDay { get; set; }
    public int EmailsSentToday { get; set; }
    public int EmailsSentThisHour { get; set; }
    public DateTime? LastEmailSentAt { get; set; }
    public DateTime? LastScrapeAt { get; set; }
    public DateTime? NextScheduledAction { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class AutomationActionDto
{
    public string Id { get; set; } = "";
    public string CampaignId { get; set; } = "";
    public AutomationActionType Type { get; set; }
    public AutomationActionStatus Status { get; set; }
    public string? LeadId { get; set; }
    public string? PersonaId { get; set; }
    public string? TemplateId { get; set; }
    public string? GeneratedContent { get; set; }
    public string? AiReasoning { get; set; }
    public bool RequiresApproval { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? RejectionReason { get; set; }
    public int FollowUpNumber { get; set; }
    public DateTime? ScheduledAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? Error { get; set; }
    public int RetryCount { get; set; }
    public DateTime CreatedAt { get; set; }
}

public record UpdateAutomationRequest(
    AutomationMode? Mode,
    int? DailyEmailLimit,
    int? HourlyEmailLimit,
    int? SendingStartHour,
    int? SendingEndHour,
    string? Timezone,
    List<string>? ActiveDays,
    int? CooldownMinutes,
    int? FollowUpDays,
    int? MaxFollowUps,
    int? QualificationThreshold,
    int? RejectionThreshold,
    bool? AutoScrapeEnabled,
    List<string>? ScrapeSources,
    ScrapeFrequency? ScrapeFrequency,
    int? MaxLeadsPerScrape,
    object? ScrapeCriteria,
    bool? RampUpEnabled,
    int? RampUpStartLimit,
    int? RampUpIncreasePerDay
);

public record SetModeRequest(AutomationMode Mode);
public record PauseRequest(string? Reason);
public record QueueActionRequest(
    AutomationActionType Type,
    string? LeadId,
    string? PersonaId,
    string? TemplateId,
    object? InputData,
    DateTime? ScheduledAt
);
public record ApproveActionRequest(string? ModifiedContent);
public record RejectActionRequest(string? Reason);
public record QueueAllLeadsRequest(string? PersonaId, string? TemplateId, string? Context, int? Limit);

#endregion
