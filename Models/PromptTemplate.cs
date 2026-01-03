using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

/// <summary>
/// Prompt template for AI-powered features
/// </summary>
[Index(nameof(AppId))]
[Index(nameof(Type))]
[Index(nameof(IsActive))]
[Index(nameof(IsDefault))]
[Index(nameof(CreatedAt))]
public class PromptTemplate
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [MaxLength(36)]
    [ForeignKey(nameof(App))]
    public string? AppId { get; set; } // null = system default

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = "";

    [Required]
    [MaxLength(50)]
    public string Type { get; set; } = ""; // email, score, extract, respond, chat

    [Required]
    public string Template { get; set; } = "";

    public string? Variables { get; set; } // JSON array of variable names

    [MaxLength(500)]
    public string? Description { get; set; }

    public bool IsDefault { get; set; } = false;
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public App? App { get; set; }
}

public static class PromptTypes
{
    public const string Email = "email";
    public const string LeadScore = "score";
    public const string Extract = "extract";
    public const string Respond = "respond";
    public const string Chat = "chat";
    public const string Summarize = "summarize";
}
