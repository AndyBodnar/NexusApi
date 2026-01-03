using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

[Index(nameof(Name))]
[Index(nameof(Status))]
[Index(nameof(CreatedAt))]
public class AgentTeam
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = "";

    [MaxLength(500)]
    public string? Description { get; set; }

    [Required]
    [MaxLength(20)]
    public string Status { get; set; } = "active"; // active, inactive

    [Range(1, 10000)]
    public int MaxCapacity { get; set; } = 100;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public List<AgentPersona> Members { get; set; } = new();
}
