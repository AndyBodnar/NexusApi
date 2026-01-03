using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

[Index(nameof(AppId), nameof(Email), IsUnique = true)]
[Index(nameof(AppId))]
[Index(nameof(Email))]
[Index(nameof(Status))]
[Index(nameof(CreatedAt))]
public class AppUser
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(36)]
    [ForeignKey(nameof(App))]
    public string AppId { get; set; } = "";

    [Required]
    [EmailAddress]
    [MaxLength(255)]
    public string Email { get; set; } = "";

    [Required]
    [MaxLength(255)]
    public string PasswordHash { get; set; } = "";

    [MaxLength(100)]
    public string? FirstName { get; set; }

    [MaxLength(100)]
    public string? LastName { get; set; }

    [Required]
    [MaxLength(20)]
    public string Role { get; set; } = "user"; // user, admin

    [Required]
    [MaxLength(20)]
    public string Status { get; set; } = "active"; // active, inactive, suspended

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }

    [MaxLength(512)]
    public string? RefreshToken { get; set; }
    public DateTime? RefreshTokenExpiry { get; set; }

    /// <summary>
    /// Force password change on next login (set for seeded accounts)
    /// </summary>
    public bool MustChangePassword { get; set; } = false;

    // Navigation
    public App? App { get; set; }
}
