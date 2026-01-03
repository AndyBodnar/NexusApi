using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

/// <summary>
/// Campaign automation configuration for Nuclear Option / AI Autopilot
/// </summary>
[Index(nameof(CampaignId), IsUnique = true)]
[Index(nameof(Mode))]
[Index(nameof(IsPaused))]
[Index(nameof(CreatedAt))]
public class CampaignAutomation
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(36)]
    [ForeignKey(nameof(Campaign))]
    public string CampaignId { get; set; } = "";

    /// <summary>
    /// Automation mode: Manual, Assisted, or Autopilot
    /// </summary>
    public AutomationMode Mode { get; set; } = AutomationMode.Manual;

    // Sending limits
    [Range(1, 10000)]
    public int DailyEmailLimit { get; set; } = 50;

    [Range(1, 1000)]
    public int HourlyEmailLimit { get; set; } = 10;

    [Range(0, 23)]
    public int SendingStartHour { get; set; } = 9; // 9 AM

    [Range(0, 23)]
    public int SendingEndHour { get; set; } = 17; // 5 PM

    [Required]
    [MaxLength(50)]
    public string Timezone { get; set; } = "America/Los_Angeles";

    /// <summary>
    /// Days of week when sending is active (JSON array: ["Mon","Tue",...])
    /// </summary>
    [Required]
    public string ActiveDays { get; set; } = "[\"Mon\",\"Tue\",\"Wed\",\"Thu\",\"Fri\"]";

    /// <summary>
    /// Minutes to wait between sending emails
    /// </summary>
    [Range(0, 1440)]
    public int CooldownMinutes { get; set; } = 5;

    // Follow-up settings
    [Range(1, 365)]
    public int FollowUpDays { get; set; } = 3;

    [Range(0, 100)]
    public int MaxFollowUps { get; set; } = 3;

    /// <summary>
    /// Lead score threshold for auto-qualification (0-100)
    /// </summary>
    [Range(0, 100)]
    public int QualificationThreshold { get; set; } = 70;

    [Range(0, 100)]
    public int RejectionThreshold { get; set; } = 30;

    // Auto-scrape settings
    public bool AutoScrapeEnabled { get; set; } = false;

    /// <summary>
    /// Scrape sources (JSON array: ["linkedin","apollo",...])
    /// </summary>
    public string ScrapeSources { get; set; } = "[]";

    /// <summary>
    /// Scrape frequency: Manual, Hourly, Daily, Weekly
    /// </summary>
    public ScrapeFrequency ScrapeFrequency { get; set; } = ScrapeFrequency.Manual;

    [Range(1, 10000)]
    public int MaxLeadsPerScrape { get; set; } = 100;

    /// <summary>
    /// Scrape criteria (JSON object with filters)
    /// </summary>
    public string ScrapeCriteria { get; set; } = "{}";

    // Pause state
    public bool IsPaused { get; set; } = false;
    public DateTime? PausedAt { get; set; }

    [MaxLength(36)]
    public string? PausedBy { get; set; }

    [MaxLength(500)]
    public string? PauseReason { get; set; }

    // Ramp-up settings (for new email accounts)
    public bool RampUpEnabled { get; set; } = false;

    [Range(1, 100)]
    public int RampUpStartLimit { get; set; } = 5;

    [Range(1, 100)]
    public int RampUpIncreasePerDay { get; set; } = 5;

    // Stats tracking
    [Range(0, int.MaxValue)]
    public int EmailsSentToday { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int EmailsSentThisHour { get; set; } = 0;

    public DateTime? LastEmailSentAt { get; set; }
    public DateTime? LastScrapeAt { get; set; }
    public DateTime? NextScheduledAction { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // Navigation
    public AgentCampaign? Campaign { get; set; }
}

public enum AutomationMode
{
    /// <summary>
    /// All actions require manual execution
    /// </summary>
    Manual = 0,

    /// <summary>
    /// AI generates drafts for approval before sending
    /// </summary>
    Assisted = 1,

    /// <summary>
    /// AI acts fully autonomously within configured limits
    /// </summary>
    Autopilot = 2
}

public enum ScrapeFrequency
{
    Manual = 0,
    Hourly = 1,
    Daily = 2,
    Weekly = 3
}
