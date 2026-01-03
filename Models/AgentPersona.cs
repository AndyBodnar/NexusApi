using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

[Index(nameof(TeamId))]
[Index(nameof(Email))]
[Index(nameof(Status))]
[Index(nameof(Role))]
[Index(nameof(CreatedAt))]
public class AgentPersona
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [MaxLength(36)]
    [ForeignKey(nameof(Team))]
    public string? TeamId { get; set; }

    // Identity
    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = "";

    [MaxLength(100)]
    public string? FirstName { get; set; }

    [MaxLength(100)]
    public string? LastName { get; set; }

    [EmailAddress]
    [MaxLength(255)]
    public string? Email { get; set; }

    [MaxLength(30)]
    public string? Phone { get; set; }

    [MaxLength(500)]
    public string? PhotoUrl { get; set; }

    [MaxLength(500)]
    public string? Avatar { get; set; }

    [MaxLength(100)]
    public string? Title { get; set; }

    [MaxLength(100)]
    public string? Department { get; set; }

    [MaxLength(200)]
    public string? Company { get; set; }

    [MaxLength(2000)]
    public string? Bio { get; set; }

    [MaxLength(500)]
    public string? LinkedInUrl { get; set; }

    // Config
    [Required]
    [MaxLength(20)]
    public string Role { get; set; } = "sdr"; // sdr, ae, manager

    [Required]
    [MaxLength(20)]
    public string Status { get; set; } = "active"; // active, inactive

    public bool IsActive { get; set; } = true;

    [Required]
    [MaxLength(30)]
    public string Tone { get; set; } = "professional"; // professional, friendly, casual

    public string? Personality { get; set; } // JSON config

    [MaxLength(2000)]
    public string? EmailSignature { get; set; }

    [MaxLength(50)]
    public string? Timezone { get; set; }

    [MaxLength(100)]
    public string? WorkingHours { get; set; }

    // Stats
    [Range(0, int.MaxValue)]
    public int TotalInteractions { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int SuccessfulInteractions { get; set; } = 0;

    [Range(0, double.MaxValue)]
    public double AvgResponseTime { get; set; } = 0;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public AgentTeam? Team { get; set; }
    public List<AgentLead> Leads { get; set; } = new();
}
