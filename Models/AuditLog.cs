using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

/// <summary>
/// Audit log for tracking user and admin actions
/// </summary>
[Index(nameof(AppId))]
[Index(nameof(UserId))]
[Index(nameof(AdminId))]
[Index(nameof(Action))]
[Index(nameof(EntityType))]
[Index(nameof(EntityId))]
[Index(nameof(Timestamp))]
[Index(nameof(CreatedAt))]
public class AuditLog
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [MaxLength(36)]
    [ForeignKey("App")]
    public string? AppId { get; set; }

    [MaxLength(36)]
    [ForeignKey("User")]
    public string? UserId { get; set; }

    [MaxLength(36)]
    [ForeignKey("Admin")]
    public string? AdminId { get; set; }

    [Required]
    [MaxLength(100)]
    public string Action { get; set; } = "";

    [MaxLength(50)]
    public string? EntityType { get; set; }

    [MaxLength(36)]
    public string? EntityId { get; set; }

    public string? Details { get; set; } // JSON

    [MaxLength(50)]
    public string? IpAddress { get; set; }

    [MaxLength(500)]
    public string? UserAgent { get; set; }

    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public App? App { get; set; }
    public AppUser? User { get; set; }
    public SuperAdmin? Admin { get; set; }
}
