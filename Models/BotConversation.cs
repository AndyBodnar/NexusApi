using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Models;

/// <summary>
/// Represents a chat conversation with the AI bot
/// </summary>
[Index(nameof(AppId))]
[Index(nameof(UserId))]
[Index(nameof(PersonaId))]
[Index(nameof(Context))]
[Index(nameof(IsArchived))]
[Index(nameof(CreatedAt))]
[Index(nameof(UpdatedAt))]
public class BotConversation
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [MaxLength(36)]
    [ForeignKey(nameof(App))]
    public string? AppId { get; set; }

    [Required]
    [MaxLength(36)]
    public string UserId { get; set; } = "";

    [MaxLength(36)]
    [ForeignKey(nameof(Persona))]
    public string? PersonaId { get; set; }

    /// <summary>
    /// Conversation title (auto-generated or user-set)
    /// </summary>
    [Required]
    [MaxLength(200)]
    public string Title { get; set; } = "New Conversation";

    /// <summary>
    /// Conversation context/type: general, campaign, lead, persona, etc.
    /// </summary>
    [Required]
    [MaxLength(50)]
    public string Context { get; set; } = "general";

    /// <summary>
    /// Related entity ID (campaign ID, lead ID, etc.)
    /// </summary>
    [MaxLength(36)]
    public string? ContextEntityId { get; set; }

    /// <summary>
    /// System prompt override for this conversation
    /// </summary>
    public string? SystemPrompt { get; set; }

    /// <summary>
    /// Whether this conversation is archived
    /// </summary>
    public bool IsArchived { get; set; } = false;

    /// <summary>
    /// Total message count in this conversation
    /// </summary>
    [Range(0, int.MaxValue)]
    public int MessageCount { get; set; } = 0;

    /// <summary>
    /// Total tokens used in this conversation
    /// </summary>
    [Range(0, int.MaxValue)]
    public int TotalTokensUsed { get; set; } = 0;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public App? App { get; set; }
    public AgentPersona? Persona { get; set; }
    public List<BotMessage> Messages { get; set; } = new();
}

/// <summary>
/// Individual message in a bot conversation
/// </summary>
[Index(nameof(ConversationId))]
[Index(nameof(Role))]
[Index(nameof(CreatedAt))]
public class BotMessage
{
    [Key]
    [MaxLength(36)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(36)]
    [ForeignKey(nameof(Conversation))]
    public string ConversationId { get; set; } = "";

    /// <summary>
    /// Message role: user, assistant, system
    /// </summary>
    public MessageRole Role { get; set; }

    /// <summary>
    /// Message content (text or JSON for structured responses)
    /// </summary>
    [Required]
    public string Content { get; set; } = "";

    /// <summary>
    /// Optional metadata (JSON) - could contain action buttons, code blocks, etc.
    /// </summary>
    public string? Metadata { get; set; }

    /// <summary>
    /// Tokens used for this message
    /// </summary>
    [Range(0, int.MaxValue)]
    public int TokenCount { get; set; } = 0;

    /// <summary>
    /// Model used for generating this response (for assistant messages)
    /// </summary>
    [MaxLength(100)]
    public string? Model { get; set; }

    /// <summary>
    /// Response latency in ms (for assistant messages)
    /// </summary>
    [Range(0, int.MaxValue)]
    public int? LatencyMs { get; set; }

    /// <summary>
    /// Whether this message contains executable actions
    /// </summary>
    public bool HasActions { get; set; } = false;

    /// <summary>
    /// Actions extracted from this message (JSON array)
    /// </summary>
    public string? Actions { get; set; }

    /// <summary>
    /// Whether actions have been executed
    /// </summary>
    public bool ActionsExecuted { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public BotConversation? Conversation { get; set; }
}

public enum MessageRole
{
    User = 0,
    Assistant = 1,
    System = 2
}

/// <summary>
/// Predefined bot commands that can be executed
/// </summary>
public class BotCommand
{
    [Required]
    [MaxLength(50)]
    public string Name { get; set; } = "";

    [MaxLength(500)]
    public string Description { get; set; } = "";

    [Required]
    [MaxLength(50)]
    public string Category { get; set; } = "general";

    public string? Parameters { get; set; } // JSON schema

    public bool RequiresConfirmation { get; set; } = false;
    public bool IsEnabled { get; set; } = true;
}
