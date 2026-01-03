using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

[Index(nameof(Slug), IsUnique = true)]
[Index(nameof(Status))]
[Index(nameof(CreatedAt))]
public class App
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = "";

    [Required]
    [MaxLength(50)]
    public string Slug { get; set; } = "";

    [MaxLength(500)]
    public string? Description { get; set; }

    [Required]
    [MaxLength(20)]
    public string Status { get; set; } = "active"; // active, suspended, pending

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public List<AppUser> Users { get; set; } = new();
    public List<ApiKey> ApiKeys { get; set; } = new();
    public List<AgentCampaign> Campaigns { get; set; } = new();
    public List<EmailAccount> EmailAccounts { get; set; } = new();
}
