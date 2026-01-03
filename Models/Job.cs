using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

/// <summary>
/// Background job for tracking async operations
/// </summary>
[Index(nameof(AppId))]
[Index(nameof(Status))]
[Index(nameof(CreatedAt))]
[Index(nameof(ScheduledAt))]
public class Job
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [MaxLength(36)]
    [ForeignKey(nameof(App))]
    public string? AppId { get; set; }

    [MaxLength(36)]
    public string? UserId { get; set; }

    [MaxLength(36)]
    [ForeignKey(nameof(Campaign))]
    public string? CampaignId { get; set; }

    // Job Info
    [Required]
    [MaxLength(50)]
    public string Type { get; set; } = ""; // scrape, import, export, email_blast, lead_scoring, report_generation

    [Required]
    [MaxLength(200)]
    public string Name { get; set; } = "";

    [MaxLength(1000)]
    public string? Description { get; set; }

    // Status
    public JobStatus Status { get; set; } = JobStatus.Pending;

    [Range(0, 100)]
    public int Progress { get; set; } = 0;

    [MaxLength(200)]
    public string? CurrentStep { get; set; }

    // Input/Output
    public string? InputData { get; set; } // JSON
    public string? OutputData { get; set; } // JSON

    [MaxLength(500)]
    public string? ResultUrl { get; set; } // For downloadable results

    // Stats
    [Range(0, int.MaxValue)]
    public int TotalItems { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int ProcessedItems { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int SuccessCount { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int FailureCount { get; set; } = 0;

    // Error Handling
    [MaxLength(500)]
    public string? ErrorMessage { get; set; }

    public string? ErrorDetails { get; set; } // Stack trace or detailed error

    [Range(0, 100)]
    public int RetryCount { get; set; } = 0;

    [Range(0, 100)]
    public int MaxRetries { get; set; } = 3;

    // Timing
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? ScheduledAt { get; set; }

    [NotMapped]
    public long? DurationMs => CompletedAt.HasValue && StartedAt.HasValue
        ? (long)(CompletedAt.Value - StartedAt.Value).TotalMilliseconds
        : null;

    // Priority
    public JobPriority Priority { get; set; } = JobPriority.Normal;

    // Navigation
    public App? App { get; set; }
    public AgentCampaign? Campaign { get; set; }
}

public enum JobStatus
{
    Pending,
    Queued,
    Running,
    Completed,
    Failed,
    Cancelled,
    Paused
}

public enum JobPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Critical = 3
}
