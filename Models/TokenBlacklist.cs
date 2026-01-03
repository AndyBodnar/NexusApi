using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

/// <summary>
/// Stores invalidated JWT tokens (e.g., on logout) until they naturally expire.
/// This prevents reuse of tokens after logout.
/// </summary>
[Index(nameof(TokenHash))]
[Index(nameof(ExpiresAt))]
public class TokenBlacklist
{
    [Key]
    public int Id { get; set; }

    /// <summary>
    /// SHA256 hash of the JWT token (we don't store the actual token)
    /// </summary>
    [Required]
    [MaxLength(64)]
    public string TokenHash { get; set; } = "";

    /// <summary>
    /// When the token naturally expires (for cleanup purposes)
    /// </summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>
    /// When the token was blacklisted
    /// </summary>
    public DateTime BlacklistedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// User ID who owned the token (for audit purposes)
    /// </summary>
    [MaxLength(36)]
    public string? UserId { get; set; }

    /// <summary>
    /// Reason for blacklisting (logout, password_change, admin_revoke, etc.)
    /// </summary>
    [MaxLength(50)]
    public string Reason { get; set; } = "logout";
}
