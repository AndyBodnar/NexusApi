using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

[Index(nameof(Email), IsUnique = true)]
[Index(nameof(CreatedAt))]
public class SuperAdmin
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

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

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }

    /// <summary>
    /// Force password change on next login (set for seeded accounts)
    /// </summary>
    public bool MustChangePassword { get; set; } = false;

    /// <summary>
    /// Refresh token for session management (stored server-side)
    /// </summary>
    [MaxLength(512)]
    public string? RefreshToken { get; set; }

    /// <summary>
    /// Refresh token expiry for session management
    /// </summary>
    public DateTime? RefreshTokenExpiry { get; set; }
}
