using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

/// <summary>
/// Password reset token for users
/// </summary>
[Index(nameof(AppId))]
[Index(nameof(UserId))]
[Index(nameof(AdminId))]
[Index(nameof(Email))]
[Index(nameof(Token))]
[Index(nameof(IsUsed))]
[Index(nameof(ExpiresAt))]
[Index(nameof(CreatedAt))]
public class PasswordReset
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
    public string? AdminId { get; set; } // For super admin resets

    [Required]
    [EmailAddress]
    [MaxLength(255)]
    public string Email { get; set; } = "";

    [Required]
    [MaxLength(255)]
    public string Token { get; set; } = "";

    public bool IsUsed { get; set; } = false;

    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UsedAt { get; set; }

    [MaxLength(50)]
    public string? IpAddress { get; set; }

    [NotMapped]
    public bool IsExpired => DateTime.UtcNow > ExpiresAt;

    [NotMapped]
    public bool IsValid => !IsUsed && !IsExpired;

    // Navigation
    public App? App { get; set; }
    public AppUser? User { get; set; }
    public SuperAdmin? Admin { get; set; }
}
