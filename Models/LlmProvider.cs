using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

[Index(nameof(AppId))]
[Index(nameof(ProviderType))]
[Index(nameof(IsEnabled))]
[Index(nameof(Priority))]
public class LlmProvider
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [MaxLength(36)]
    [ForeignKey(nameof(App))]
    public string? AppId { get; set; } // null = global/system level

    [Required]
    [MaxLength(30)]
    public string ProviderType { get; set; } = "dev_collective"; // dev_collective, anthropic, openai

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = "";

    public bool IsEnabled { get; set; } = false;

    [Range(0, 1000)]
    public int Priority { get; set; } = 0; // Lower = higher priority

    [MaxLength(512)]
    public string? ApiKeyEncrypted { get; set; }

    [MaxLength(500)]
    public string? Endpoint { get; set; } // For dev_collective VPS

    [MaxLength(100)]
    public string? DefaultModel { get; set; }

    [Range(0.0, 2.0)]
    public double Temperature { get; set; } = 0.7;

    [Range(1, 100000)]
    public int MaxTokens { get; set; } = 2000;

    [Range(1, 600)]
    public int TimeoutSeconds { get; set; } = 30;

    [Range(0, 10)]
    public int RetryAttempts { get; set; } = 3;

    public bool UseFallback { get; set; } = true;

    [Range(0, 60000)]
    public int FallbackDelayMs { get; set; } = 1000;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastSuccessAt { get; set; }
    public DateTime? LastErrorAt { get; set; }

    [MaxLength(1000)]
    public string? LastError { get; set; }

    // Navigation
    public App? App { get; set; }
    public List<LlmUsageLog> UsageLogs { get; set; } = new();
}

public enum LlmProviderType
{
    DevCollective,
    Anthropic,
    OpenAI
}
