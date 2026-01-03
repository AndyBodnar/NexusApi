using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using DevApi.Models;
using DevApi.Services;

namespace DevApi.Controllers;

[ApiController]
[Route("api/bot")]
[Authorize]
public class BotController : ControllerBase
{
    private readonly BotChatService _botChat;
    private readonly ILogger<BotController> _logger;

    public BotController(BotChatService botChat, ILogger<BotController> logger)
    {
        _botChat = botChat;
        _logger = logger;
    }

    /// <summary>
    /// Get bot status
    /// </summary>
    [HttpGet("status")]
    public async Task<IActionResult> GetStatus()
    {
        var status = await _botChat.GetStatusAsync();
        return Ok(status);
    }

    /// <summary>
    /// Get available commands
    /// </summary>
    [HttpGet("commands")]
    public IActionResult GetCommands()
    {
        var commands = _botChat.GetCommands();
        return Ok(commands);
    }

    /// <summary>
    /// Get suggested prompts for a context
    /// </summary>
    [HttpGet("prompts")]
    public IActionResult GetSuggestedPrompts([FromQuery] string context = "general")
    {
        var prompts = _botChat.GetSuggestedPrompts(context);
        return Ok(prompts);
    }

    #region Conversations

    /// <summary>
    /// List user's conversations
    /// </summary>
    [HttpGet("conversations")]
    public async Task<IActionResult> ListConversations(
        [FromQuery] string? appId = null,
        [FromQuery] bool includeArchived = false,
        [FromQuery] int limit = 20)
    {
        var userId = User.FindFirst("sub")?.Value ?? "unknown";
        var conversations = await _botChat.ListConversationsAsync(userId, appId, includeArchived, limit);

        return Ok(conversations.Select(c => new ConversationDto
        {
            Id = c.Id,
            Title = c.Title,
            Context = c.Context,
            ContextEntityId = c.ContextEntityId,
            MessageCount = c.MessageCount,
            TotalTokensUsed = c.TotalTokensUsed,
            IsArchived = c.IsArchived,
            LastMessage = c.Messages.FirstOrDefault()?.Content,
            CreatedAt = c.CreatedAt,
            UpdatedAt = c.UpdatedAt
        }));
    }

    /// <summary>
    /// Get or create a conversation
    /// </summary>
    [HttpPost("conversations")]
    public async Task<IActionResult> CreateConversation([FromBody] CreateConversationRequest request)
    {
        var userId = User.FindFirst("sub")?.Value ?? "unknown";
        var conversation = await _botChat.GetOrCreateConversationAsync(
            userId,
            request.AppId,
            request.PersonaId,
            request.Context ?? "general",
            request.ContextEntityId);

        return Ok(new ConversationDto
        {
            Id = conversation.Id,
            Title = conversation.Title,
            Context = conversation.Context,
            ContextEntityId = conversation.ContextEntityId,
            MessageCount = conversation.MessageCount,
            TotalTokensUsed = conversation.TotalTokensUsed,
            IsArchived = conversation.IsArchived,
            CreatedAt = conversation.CreatedAt,
            UpdatedAt = conversation.UpdatedAt
        });
    }

    /// <summary>
    /// Get conversation with messages
    /// </summary>
    [HttpGet("conversations/{id}")]
    public async Task<IActionResult> GetConversation(string id)
    {
        var conversation = await _botChat.GetConversationAsync(id);
        if (conversation == null)
            return NotFound();

        return Ok(new ConversationDetailDto
        {
            Id = conversation.Id,
            Title = conversation.Title,
            Context = conversation.Context,
            ContextEntityId = conversation.ContextEntityId,
            MessageCount = conversation.MessageCount,
            TotalTokensUsed = conversation.TotalTokensUsed,
            IsArchived = conversation.IsArchived,
            CreatedAt = conversation.CreatedAt,
            UpdatedAt = conversation.UpdatedAt,
            Messages = conversation.Messages.Select(m => new MessageDto
            {
                Id = m.Id,
                Role = m.Role.ToString().ToLower(),
                Content = m.Content,
                HasActions = m.HasActions,
                Actions = m.Actions,
                TokenCount = m.TokenCount,
                Model = m.Model,
                LatencyMs = m.LatencyMs,
                CreatedAt = m.CreatedAt
            }).ToList()
        });
    }

    /// <summary>
    /// Get messages for a conversation
    /// </summary>
    [HttpGet("conversations/{id}/messages")]
    public async Task<IActionResult> GetMessages(string id, [FromQuery] int limit = 50, [FromQuery] int offset = 0)
    {
        var conversation = await _botChat.GetConversationAsync(id);
        if (conversation == null)
            return NotFound();

        var messages = conversation.Messages
            .Skip(offset)
            .Take(limit)
            .Select(m => new MessageDto
            {
                Id = m.Id,
                Role = m.Role.ToString().ToLower(),
                Content = m.Content,
                HasActions = m.HasActions,
                Actions = m.Actions,
                TokenCount = m.TokenCount,
                Model = m.Model,
                LatencyMs = m.LatencyMs,
                CreatedAt = m.CreatedAt
            })
            .ToList();

        return Ok(new { messages, total = conversation.Messages.Count });
    }

    /// <summary>
    /// Archive a conversation
    /// </summary>
    [HttpPost("conversations/{id}/archive")]
    public async Task<IActionResult> ArchiveConversation(string id)
    {
        var userId = User.FindFirst("sub")?.Value ?? "unknown";
        var success = await _botChat.ArchiveConversationAsync(id, userId);

        if (!success)
            return NotFound();

        return Ok(new { archived = true });
    }

    /// <summary>
    /// Delete a conversation
    /// </summary>
    [HttpDelete("conversations/{id}")]
    public async Task<IActionResult> DeleteConversation(string id)
    {
        var userId = User.FindFirst("sub")?.Value ?? "unknown";
        var success = await _botChat.DeleteConversationAsync(id, userId);

        if (!success)
            return NotFound();

        return NoContent();
    }

    #endregion

    #region Chat

    /// <summary>
    /// Send a message and get a response
    /// </summary>
    [HttpPost("chat")]
    public async Task<IActionResult> Chat([FromBody] ChatRequest request, CancellationToken cancellationToken)
    {
        var userId = User.FindFirst("sub")?.Value ?? "unknown";

        // Get or create conversation
        string conversationId;
        if (!string.IsNullOrEmpty(request.ConversationId))
        {
            conversationId = request.ConversationId;
        }
        else
        {
            var conversation = await _botChat.GetOrCreateConversationAsync(
                userId,
                request.AppId,
                request.PersonaId,
                request.Context ?? "general",
                request.ContextEntityId);
            conversationId = conversation.Id;
        }

        // Process message
        var response = await _botChat.ProcessMessageAsync(conversationId, request.Message, cancellationToken);

        return Ok(new ChatResponseDto
        {
            ConversationId = conversationId,
            Message = new MessageDto
            {
                Id = response.Id,
                Role = response.Role.ToString().ToLower(),
                Content = response.Content,
                HasActions = response.HasActions,
                Actions = response.Actions,
                TokenCount = response.TokenCount,
                Model = response.Model,
                LatencyMs = response.LatencyMs,
                CreatedAt = response.CreatedAt
            }
        });
    }

    /// <summary>
    /// Stream a chat response (SSE)
    /// </summary>
    [HttpPost("chat/stream")]
    public async Task StreamChat([FromBody] ChatRequest request, CancellationToken cancellationToken)
    {
        Response.ContentType = "text/event-stream";
        Response.Headers.Append("Cache-Control", "no-cache");
        Response.Headers.Append("Connection", "keep-alive");

        var userId = User.FindFirst("sub")?.Value ?? "unknown";

        // Get or create conversation
        string conversationId;
        if (!string.IsNullOrEmpty(request.ConversationId))
        {
            conversationId = request.ConversationId;
        }
        else
        {
            var conversation = await _botChat.GetOrCreateConversationAsync(
                userId,
                request.AppId,
                request.PersonaId,
                request.Context ?? "general",
                request.ContextEntityId);
            conversationId = conversation.Id;
        }

        // Send conversation ID first
        await Response.WriteAsync($"data: {{\"type\":\"conversation\",\"id\":\"{conversationId}\"}}\n\n", cancellationToken);
        await Response.Body.FlushAsync(cancellationToken);

        // Stream response
        await foreach (var chunk in _botChat.StreamResponseAsync(conversationId, request.Message, cancellationToken))
        {
            var escapedChunk = System.Text.Json.JsonSerializer.Serialize(chunk);
            await Response.WriteAsync($"data: {{\"type\":\"chunk\",\"content\":{escapedChunk}}}\n\n", cancellationToken);
            await Response.Body.FlushAsync(cancellationToken);
        }

        // Send completion signal
        await Response.WriteAsync("data: {\"type\":\"done\"}\n\n", cancellationToken);
        await Response.Body.FlushAsync(cancellationToken);
    }

    /// <summary>
    /// Quick chat without conversation management
    /// </summary>
    [HttpPost("quick-chat")]
    public async Task<IActionResult> QuickChat([FromBody] QuickChatRequest request, CancellationToken cancellationToken)
    {
        var userId = User.FindFirst("sub")?.Value ?? "unknown";

        // Create temporary conversation
        var conversation = await _botChat.GetOrCreateConversationAsync(userId, request.AppId);
        var response = await _botChat.ProcessMessageAsync(conversation.Id, request.Message, cancellationToken);

        return Ok(new
        {
            response = response.Content,
            hasActions = response.HasActions,
            actions = response.Actions,
            tokenCount = response.TokenCount,
            latencyMs = response.LatencyMs
        });
    }

    #endregion
}

#region DTOs

public record CreateConversationRequest(
    string? AppId,
    string? PersonaId,
    string? Context,
    string? ContextEntityId
);

public record ChatRequest(
    string Message,
    string? ConversationId,
    string? AppId,
    string? PersonaId,
    string? Context,
    string? ContextEntityId
);

public record QuickChatRequest(string Message, string? AppId);

public class ConversationDto
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Context { get; set; } = "";
    public string? ContextEntityId { get; set; }
    public int MessageCount { get; set; }
    public int TotalTokensUsed { get; set; }
    public bool IsArchived { get; set; }
    public string? LastMessage { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class ConversationDetailDto : ConversationDto
{
    public List<MessageDto> Messages { get; set; } = new();
}

public class MessageDto
{
    public string Id { get; set; } = "";
    public string Role { get; set; } = "";
    public string Content { get; set; } = "";
    public bool HasActions { get; set; }
    public string? Actions { get; set; }
    public int TokenCount { get; set; }
    public string? Model { get; set; }
    public int? LatencyMs { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ChatResponseDto
{
    public string ConversationId { get; set; } = "";
    public MessageDto Message { get; set; } = new();
}

#endregion
