using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

[Index(nameof(AppId))]
[Index(nameof(ProviderId))]
[Index(nameof(ProviderType))]
[Index(nameof(Success))]
[Index(nameof(CreatedAt))]
[Index(nameof(RequestType))]
public class LlmUsageLog
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [MaxLength(36)]
    [ForeignKey(nameof(App))]
    public string? AppId { get; set; }

    [Required]
    [MaxLength(36)]
    [ForeignKey(nameof(Provider))]
    public string ProviderId { get; set; } = "";

    [Required]
    [MaxLength(30)]
    public string ProviderType { get; set; } = "";

    [MaxLength(100)]
    public string? Model { get; set; }

    [Range(0, int.MaxValue)]
    public int PromptTokens { get; set; }

    [Range(0, int.MaxValue)]
    public int CompletionTokens { get; set; }

    [Range(0, int.MaxValue)]
    public int TotalTokens { get; set; }

    [Range(0, 10000)]
    public decimal? CostUsd { get; set; }

    [Range(0, int.MaxValue)]
    public int LatencyMs { get; set; }

    public bool Success { get; set; }

    [MaxLength(1000)]
    public string? ErrorMessage { get; set; }

    [MaxLength(50)]
    public string? RequestType { get; set; } // email_gen, lead_score, chat, extract, respond

    [MaxLength(100)]
    public string? RequestId { get; set; } // For tracking related requests

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public App? App { get; set; }
    public LlmProvider? Provider { get; set; }
}
