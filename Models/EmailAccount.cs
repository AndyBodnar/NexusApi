using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

[Index(nameof(AppId))]
[Index(nameof(Email))]
[Index(nameof(Status))]
[Index(nameof(AppId), nameof(Email), IsUnique = true)]
public class EmailAccount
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
    [MaxLength(100)]
    public string Name { get; set; } = "";

    [Required]
    [MaxLength(20)]
    public string Provider { get; set; } = "gmail"; // gmail, outlook, smtp

    [Required]
    [MaxLength(20)]
    public string Status { get; set; } = "active"; // active, inactive, warming

    public bool IsVerified { get; set; } = false;

    // SMTP Config
    [MaxLength(255)]
    public string? SmtpHost { get; set; }

    [Range(1, 65535)]
    public int SmtpPort { get; set; } = 587;

    [MaxLength(255)]
    public string? SmtpUsername { get; set; }

    [MaxLength(512)]
    public string? SmtpPassword { get; set; }

    // IMAP Config
    [MaxLength(255)]
    public string? ImapHost { get; set; }

    [Range(1, 65535)]
    public int ImapPort { get; set; } = 993;

    [MaxLength(255)]
    public string? ImapUsername { get; set; }

    [MaxLength(512)]
    public string? ImapPassword { get; set; }

    // API Key for SendGrid/Mailgun/etc (encrypted)
    [MaxLength(512)]
    public string? ApiKey { get; set; }

    // Credentials (encrypted)
    public string? EncryptedCredentials { get; set; }

    // Sending Limits
    [Range(1, 10000)]
    public int DailyLimit { get; set; } = 50;

    [Range(0, int.MaxValue)]
    public int SentToday { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int WarmupDaysCompleted { get; set; } = 0;

    // Stats
    [Range(0, int.MaxValue)]
    public int TotalSent { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int TotalDelivered { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int TotalOpened { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int TotalClicked { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int TotalReplied { get; set; } = 0;

    [Range(0, int.MaxValue)]
    public int TotalBounced { get; set; } = 0;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastSyncAt { get; set; }

    // Navigation
    public App? App { get; set; }
}
