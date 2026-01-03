using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

[Index(nameof(AppId))]
[Index(nameof(KeyPrefix))]
[Index(nameof(IsActive))]
[Index(nameof(CreatedAt))]
public class ApiKey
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

    [Required]
    [MaxLength(512)]
    public string KeyHash { get; set; } = "";

    [Required]
    [MaxLength(12)]
    public string KeyPrefix { get; set; } = ""; // First 8 chars for display

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastUsedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }

    // Navigation
    public App? App { get; set; }
}
