using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

[Index(nameof(AppId))]
[Index(nameof(Status))]
[Index(nameof(CreatedAt))]
public class AgentCampaign
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(36)]
    [ForeignKey(nameof(App))]
    public string AppId { get; set; } = "";

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = "";

    [MaxLength(500)]
    public string? Description { get; set; }

    [Required]
    [MaxLength(20)]
    public string Status { get; set; } = "draft"; // draft, active, paused, completed

    [Required]
    [MaxLength(50)]
    public string Type { get; set; } = "outreach"; // outreach, nurture, follow-up

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    // Stats
    [Range(0, int.MaxValue)]
    public int TotalLeads { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int ContactedLeads { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int ConvertedLeads { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int RepliedLeads { get; set; } = 0;

    // Navigation
    public App? App { get; set; }
    public List<AgentLead> Leads { get; set; } = new();
}
