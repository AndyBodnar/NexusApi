using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

/// <summary>
/// Log of all email sends for tracking and analytics
/// </summary>
[Index(nameof(EmailAccountId))]
[Index(nameof(LeadId))]
[Index(nameof(CampaignId))]
[Index(nameof(Status))]
[Index(nameof(SentAt))]
[Index(nameof(ToEmail))]
public class EmailLog
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(36)]
    [ForeignKey(nameof(EmailAccount))]
    public string EmailAccountId { get; set; } = "";

    [MaxLength(36)]
    [ForeignKey(nameof(Persona))]
    public string? PersonaId { get; set; }

    [MaxLength(36)]
    [ForeignKey(nameof(Lead))]
    public string? LeadId { get; set; }

    [MaxLength(36)]
    [ForeignKey(nameof(Campaign))]
    public string? CampaignId { get; set; }

    [Required]
    [EmailAddress]
    [MaxLength(255)]
    public string ToEmail { get; set; } = "";

    [Required]
    [MaxLength(500)]
    public string Subject { get; set; } = "";

    [Required]
    [MaxLength(20)]
    public string Status { get; set; } = "pending"; // pending, sent, delivered, opened, clicked, replied, bounced, failed

    [MaxLength(255)]
    public string? MessageId { get; set; }

    [MaxLength(500)]
    public string? Error { get; set; }

    public DateTime SentAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeliveredAt { get; set; }
    public DateTime? OpenedAt { get; set; }
    public DateTime? ClickedAt { get; set; }
    public DateTime? RepliedAt { get; set; }
    public DateTime? BouncedAt { get; set; }

    // Navigation
    public EmailAccount? EmailAccount { get; set; }
    public AgentPersona? Persona { get; set; }
    public AgentLead? Lead { get; set; }
    public AgentCampaign? Campaign { get; set; }
}
