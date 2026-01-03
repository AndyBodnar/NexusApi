using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

[Index(nameof(CampaignId))]
[Index(nameof(Email))]
[Index(nameof(Status))]
[Index(nameof(CreatedAt))]
[Index(nameof(CampaignId), nameof(Email), IsUnique = true)]
public class AgentLead
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(36)]
    [ForeignKey(nameof(Campaign))]
    public string CampaignId { get; set; } = "";

    [MaxLength(36)]
    [ForeignKey(nameof(Persona))]
    public string? PersonaId { get; set; }

    // Contact Info
    [MaxLength(100)]
    public string? FirstName { get; set; }

    [MaxLength(100)]
    public string? LastName { get; set; }

    [Required]
    [EmailAddress]
    [MaxLength(255)]
    public string Email { get; set; } = "";

    [MaxLength(30)]
    public string? Phone { get; set; }

    [MaxLength(200)]
    public string? Company { get; set; }

    [MaxLength(100)]
    public string? Title { get; set; }

    [MaxLength(200)]
    public string? Location { get; set; }

    [MaxLength(500)]
    public string? LinkedInUrl { get; set; }

    [MaxLength(500)]
    public string? Website { get; set; }

    // Company Info
    [MaxLength(100)]
    public string? Industry { get; set; }

    [MaxLength(20)]
    public string? CompanySize { get; set; } // e.g., "1-10", "11-50", "51-200", etc.

    // Helper property for full name
    [NotMapped]
    public string Name => $"{FirstName} {LastName}".Trim();

    // Status
    [Required]
    [MaxLength(20)]
    public string Status { get; set; } = "new"; // new, contacted, qualified, converted, rejected

    [Range(0, 100)]
    public int Score { get; set; } = 0;

    [MaxLength(500)]
    public string? ScoreReason { get; set; }

    public DateTime? ScoredAt { get; set; }

    [Required]
    [MaxLength(50)]
    public string Source { get; set; } = "manual"; // manual, linkedin, csv, api

    // Engagement
    [Range(0, int.MaxValue)]
    public int EmailsSent { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int EmailsOpened { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int EmailsClicked { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int Replies { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int FollowUpCount { get; set; } = 0;

    public DateTime? LastContactedAt { get; set; }
    public DateTime? LastRepliedAt { get; set; }

    // Meta
    public string? Notes { get; set; }
    public string? Tags { get; set; } // JSON array
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public AgentCampaign? Campaign { get; set; }
    public AgentPersona? Persona { get; set; }
}
