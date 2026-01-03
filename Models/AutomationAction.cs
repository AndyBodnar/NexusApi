using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

/// <summary>
/// Tracks individual automation actions (scrape, email, follow-up, score)
/// </summary>
[Index(nameof(CampaignId))]
[Index(nameof(LeadId))]
[Index(nameof(Status))]
[Index(nameof(Type))]
[Index(nameof(ScheduledAt))]
[Index(nameof(CreatedAt))]
public class AutomationAction
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(36)]
    [ForeignKey(nameof(Campaign))]
    public string CampaignId { get; set; } = "";

    /// <summary>
    /// Action type: scrape, email, followup, score, qualify, reject
    /// </summary>
    public AutomationActionType Type { get; set; }

    /// <summary>
    /// Action status: pending, running, completed, failed, cancelled
    /// </summary>
    public AutomationActionStatus Status { get; set; } = AutomationActionStatus.Pending;

    /// <summary>
    /// Related lead (if applicable)
    /// </summary>
    [MaxLength(36)]
    [ForeignKey("Lead")]
    public string? LeadId { get; set; }

    /// <summary>
    /// Persona used for this action (if applicable)
    /// </summary>
    [MaxLength(36)]
    [ForeignKey("Persona")]
    public string? PersonaId { get; set; }

    /// <summary>
    /// Email template used (if applicable)
    /// </summary>
    [MaxLength(36)]
    [ForeignKey("Template")]
    public string? TemplateId { get; set; }

    /// <summary>
    /// Input data for the action (JSON)
    /// </summary>
    public string InputData { get; set; } = "{}";

    /// <summary>
    /// Output/result data from the action (JSON)
    /// </summary>
    public string OutputData { get; set; } = "{}";

    /// <summary>
    /// AI reasoning for the action (for assisted/autopilot modes)
    /// </summary>
    public string? AiReasoning { get; set; }

    /// <summary>
    /// Generated content (email body, etc.) - requires approval in Assisted mode
    /// </summary>
    public string? GeneratedContent { get; set; }

    /// <summary>
    /// Whether this action requires user approval (Assisted mode)
    /// </summary>
    public bool RequiresApproval { get; set; } = false;

    /// <summary>
    /// User who approved/rejected this action
    /// </summary>
    [MaxLength(36)]
    public string? ApprovedBy { get; set; }

    public DateTime? ApprovedAt { get; set; }

    /// <summary>
    /// Rejection reason if user rejected the action
    /// </summary>
    [MaxLength(1000)]
    public string? RejectionReason { get; set; }

    /// <summary>
    /// Follow-up sequence number (1st, 2nd, 3rd follow-up)
    /// </summary>
    [Range(0, 100)]
    public int FollowUpNumber { get; set; } = 0;

    /// <summary>
    /// Scheduled execution time
    /// </summary>
    public DateTime? ScheduledAt { get; set; }

    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    /// <summary>
    /// Error message if action failed
    /// </summary>
    [MaxLength(1000)]
    public string? Error { get; set; }

    /// <summary>
    /// Number of retry attempts
    /// </summary>
    [Range(0, 100)]
    public int RetryCount { get; set; } = 0;

    [Range(0, 100)]
    public int MaxRetries { get; set; } = 3;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public AgentCampaign? Campaign { get; set; }
    public AgentLead? Lead { get; set; }
    public AgentPersona? Persona { get; set; }
    public EmailTemplate? Template { get; set; }
}

public enum AutomationActionType
{
    /// <summary>
    /// Scrape leads from configured sources
    /// </summary>
    Scrape = 0,

    /// <summary>
    /// Send initial outreach email
    /// </summary>
    Email = 1,

    /// <summary>
    /// Send follow-up email
    /// </summary>
    FollowUp = 2,

    /// <summary>
    /// Score/qualify a lead using AI
    /// </summary>
    Score = 3,

    /// <summary>
    /// Auto-qualify lead based on threshold
    /// </summary>
    Qualify = 4,

    /// <summary>
    /// Auto-reject lead based on threshold
    /// </summary>
    Reject = 5,

    /// <summary>
    /// Research lead (enrich data)
    /// </summary>
    Research = 6,

    /// <summary>
    /// Social engagement (LinkedIn, etc.)
    /// </summary>
    SocialEngage = 7
}

public enum AutomationActionStatus
{
    /// <summary>
    /// Action is queued and waiting
    /// </summary>
    Pending = 0,

    /// <summary>
    /// Action is currently executing
    /// </summary>
    Running = 1,

    /// <summary>
    /// Action completed successfully
    /// </summary>
    Completed = 2,

    /// <summary>
    /// Action failed (check Error field)
    /// </summary>
    Failed = 3,

    /// <summary>
    /// Action was cancelled
    /// </summary>
    Cancelled = 4,

    /// <summary>
    /// Waiting for user approval (Assisted mode)
    /// </summary>
    AwaitingApproval = 5,

    /// <summary>
    /// User rejected this action
    /// </summary>
    Rejected = 6
}
