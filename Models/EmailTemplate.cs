using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

/// <summary>
/// Email template for campaign outreach
/// </summary>
[Index(nameof(AppId))]
[Index(nameof(CampaignId))]
[Index(nameof(Category))]
[Index(nameof(IsActive))]
[Index(nameof(CreatedAt))]
public class EmailTemplate
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(36)]
    [ForeignKey(nameof(App))]
    public string AppId { get; set; } = "";

    [MaxLength(36)]
    [ForeignKey(nameof(Campaign))]
    public string? CampaignId { get; set; }

    // Template Info
    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = "";

    [Required]
    [MaxLength(50)]
    public string Category { get; set; } = "custom"; // cold_outreach, follow_up, meeting_request, partnership, custom

    [Required]
    [MaxLength(500)]
    public string Subject { get; set; } = "";

    [Required]
    public string Body { get; set; } = ""; // HTML content

    public string? PlainTextBody { get; set; }

    // Variables available in template (JSON array)
    // e.g., ["firstName", "company", "title", "customField1"]
    public string? Variables { get; set; }

    // A/B Testing
    [MaxLength(500)]
    public string? SubjectVariantA { get; set; }

    [MaxLength(500)]
    public string? SubjectVariantB { get; set; }

    public bool IsAbTestEnabled { get; set; } = false;

    // Performance Stats
    [Range(0, int.MaxValue)]
    public int TimesSent { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int TimesOpened { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int TimesClicked { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int TimesReplied { get; set; } = 0;

    [NotMapped]
    public double OpenRate => TimesSent > 0 ? Math.Round((double)TimesOpened / TimesSent * 100, 1) : 0;

    [NotMapped]
    public double ClickRate => TimesSent > 0 ? Math.Round((double)TimesClicked / TimesSent * 100, 1) : 0;

    [NotMapped]
    public double ReplyRate => TimesSent > 0 ? Math.Round((double)TimesReplied / TimesSent * 100, 1) : 0;

    // Status
    public bool IsActive { get; set; } = true;
    public bool IsDefault { get; set; } = false;

    // Metadata
    [MaxLength(36)]
    public string? CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public App? App { get; set; }
    public AgentCampaign? Campaign { get; set; }
}
