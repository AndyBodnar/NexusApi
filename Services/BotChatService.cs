using System.Text.Json;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.Models;
using DevApi.Services.Llm;

namespace DevApi.Services;

/// <summary>
/// Bot chat service for AI assistant interactions
/// </summary>
public class BotChatService
{
    private readonly AppDbContext _db;
    private readonly LlmRouterService _llm;
    private readonly ILogger<BotChatService> _logger;

    private const int MaxContextMessages = 20;
    private const string DefaultSystemPrompt = @"You are an AI assistant for a sales automation platform.
You help users manage campaigns, leads, personas, and email outreach.
Be helpful, concise, and professional. When discussing data, use specific numbers when available.
If you don't know something, say so rather than making things up.";

    // Available bot commands
    private static readonly Dictionary<string, BotCommand> Commands = new()
    {
        ["help"] = new() { Name = "help", Description = "Show available commands", Category = "general" },
        ["status"] = new() { Name = "status", Description = "Show system status", Category = "system" },
        ["campaigns"] = new() { Name = "campaigns", Description = "List active campaigns", Category = "data" },
        ["leads"] = new() { Name = "leads", Description = "Search leads", Category = "data", Parameters = "{\"query\": \"string\"}" },
        ["score"] = new() { Name = "score", Description = "Score a lead", Category = "action", Parameters = "{\"leadId\": \"string\"}", RequiresConfirmation = true },
        ["send"] = new() { Name = "send", Description = "Send email to lead", Category = "action", Parameters = "{\"leadId\": \"string\"}", RequiresConfirmation = true },
        ["create-campaign"] = new() { Name = "create-campaign", Description = "Create new campaign", Category = "action", RequiresConfirmation = true },
        ["pause"] = new() { Name = "pause", Description = "Pause a campaign", Category = "action", Parameters = "{\"campaignId\": \"string\"}", RequiresConfirmation = true },
        ["resume"] = new() { Name = "resume", Description = "Resume a campaign", Category = "action", Parameters = "{\"campaignId\": \"string\"}" },
    };

    // Suggested prompts by context
    private static readonly Dictionary<string, List<string>> SuggestedPrompts = new()
    {
        ["general"] = new()
        {
            "What's the status of my campaigns?",
            "Show me my best performing leads",
            "How many emails were sent today?",
            "What's my response rate this week?",
        },
        ["campaign"] = new()
        {
            "Show me leads in this campaign",
            "What's the open rate for this campaign?",
            "Pause this campaign",
            "Add more leads to this campaign",
        },
        ["lead"] = new()
        {
            "Score this lead",
            "Draft an email to this lead",
            "Show conversation history",
            "Update lead status",
        },
    };

    public BotChatService(AppDbContext db, LlmRouterService llm, ILogger<BotChatService> logger)
    {
        _db = db;
        _llm = llm;
        _logger = logger;
    }

    #region Conversation Management

    /// <summary>
    /// Get or create a conversation
    /// </summary>
    public async Task<BotConversation> GetOrCreateConversationAsync(
        string userId,
        string? appId = null,
        string? personaId = null,
        string context = "general",
        string? contextEntityId = null)
    {
        // Try to find existing conversation for this context
        var conversation = await _db.BotConversations
            .Include(c => c.Messages.OrderByDescending(m => m.CreatedAt).Take(5))
            .FirstOrDefaultAsync(c =>
                c.UserId == userId &&
                c.AppId == appId &&
                c.Context == context &&
                c.ContextEntityId == contextEntityId &&
                !c.IsArchived);

        if (conversation != null)
            return conversation;

        // Create new conversation
        conversation = new BotConversation
        {
            UserId = userId,
            AppId = appId,
            PersonaId = personaId,
            Context = context,
            ContextEntityId = contextEntityId,
            Title = GetDefaultTitle(context)
        };

        _db.BotConversations.Add(conversation);
        await _db.SaveChangesAsync();

        return conversation;
    }

    /// <summary>
    /// Get conversation by ID
    /// </summary>
    public async Task<BotConversation?> GetConversationAsync(string conversationId)
    {
        return await _db.BotConversations
            .Include(c => c.Messages.OrderBy(m => m.CreatedAt))
            .FirstOrDefaultAsync(c => c.Id == conversationId);
    }

    /// <summary>
    /// List conversations for a user
    /// </summary>
    public async Task<List<BotConversation>> ListConversationsAsync(
        string userId,
        string? appId = null,
        bool includeArchived = false,
        int limit = 20)
    {
        var query = _db.BotConversations
            .Where(c => c.UserId == userId);

        if (appId != null)
            query = query.Where(c => c.AppId == appId);

        if (!includeArchived)
            query = query.Where(c => !c.IsArchived);

        return await query
            .AsNoTracking()
            .OrderByDescending(c => c.UpdatedAt)
            .Take(limit)
            .Include(c => c.Messages.OrderByDescending(m => m.CreatedAt).Take(1))
            .ToListAsync();
    }

    /// <summary>
    /// Archive a conversation
    /// </summary>
    public async Task<bool> ArchiveConversationAsync(string conversationId, string userId)
    {
        var conversation = await _db.BotConversations
            .FirstOrDefaultAsync(c => c.Id == conversationId && c.UserId == userId);

        if (conversation == null)
            return false;

        conversation.IsArchived = true;
        conversation.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return true;
    }

    /// <summary>
    /// Delete a conversation
    /// </summary>
    public async Task<bool> DeleteConversationAsync(string conversationId, string userId)
    {
        var conversation = await _db.BotConversations
            .FirstOrDefaultAsync(c => c.Id == conversationId && c.UserId == userId);

        if (conversation == null)
            return false;

        _db.BotConversations.Remove(conversation);
        await _db.SaveChangesAsync();

        return true;
    }

    #endregion

    #region Message Processing

    /// <summary>
    /// Process a user message and generate a response
    /// </summary>
    public async Task<BotMessage> ProcessMessageAsync(
        string conversationId,
        string userMessage,
        CancellationToken cancellationToken = default)
    {
        var conversation = await GetConversationAsync(conversationId);
        if (conversation == null)
            throw new InvalidOperationException($"Conversation {conversationId} not found");

        // Save user message
        var userMsg = new BotMessage
        {
            ConversationId = conversationId,
            Role = MessageRole.User,
            Content = userMessage
        };
        _db.BotMessages.Add(userMsg);
        await _db.SaveChangesAsync(cancellationToken);

        // Check for commands
        if (userMessage.StartsWith("/"))
        {
            return await ProcessCommandAsync(conversation, userMessage, cancellationToken);
        }

        // Build context messages
        var contextMessages = await BuildContextMessagesAsync(conversation, userMessage);

        // Get system prompt
        var systemPrompt = conversation.SystemPrompt ?? DefaultSystemPrompt;

        // Add context-specific information
        systemPrompt = await EnrichSystemPromptAsync(systemPrompt, conversation);

        // Generate response
        var startTime = DateTime.UtcNow;
        var response = await _llm.CompleteAsync(conversation.AppId, new LlmRequest
        {
            SystemPrompt = systemPrompt,
            Messages = contextMessages,
            RequestType = PromptTypes.Chat
        }, cancellationToken);

        var latencyMs = (int)(DateTime.UtcNow - startTime).TotalMilliseconds;

        // Save assistant message
        var assistantMsg = new BotMessage
        {
            ConversationId = conversationId,
            Role = MessageRole.Assistant,
            Content = response.Content ?? "I apologize, but I couldn't generate a response. Please try again.",
            TokenCount = response.TotalTokens,
            Model = response.Model,
            LatencyMs = latencyMs
        };

        // Check for action intents in response
        var actions = ExtractActions(response.Content ?? "");
        if (actions.Any())
        {
            assistantMsg.HasActions = true;
            assistantMsg.Actions = JsonSerializer.Serialize(actions);
        }

        _db.BotMessages.Add(assistantMsg);

        // Update conversation stats
        conversation.MessageCount += 2;
        conversation.TotalTokensUsed += response.TotalTokens;
        conversation.UpdatedAt = DateTime.UtcNow;

        // Auto-generate title from first message if still default
        if (conversation.Title == "New Conversation" && conversation.MessageCount <= 2)
        {
            conversation.Title = GenerateTitle(userMessage);
        }

        await _db.SaveChangesAsync(cancellationToken);

        return assistantMsg;
    }

    /// <summary>
    /// Stream a response (for real-time typing effect)
    /// Uses true LLM streaming for live token-by-token output
    /// </summary>
    public async IAsyncEnumerable<string> StreamResponseAsync(
        string conversationId,
        string userMessage,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var conversation = await GetConversationAsync(conversationId);
        if (conversation == null)
        {
            yield return "Conversation not found.";
            yield break;
        }

        // Check for commands - don't stream command responses
        if (userMessage.StartsWith("/"))
        {
            var response = await ProcessMessageAsync(conversationId, userMessage, cancellationToken);
            yield return response.Content ?? "Command executed.";
            yield break;
        }

        // Store the user message first
        var userMsg = new BotMessage
        {
            ConversationId = conversationId,
            Role = MessageRole.User,
            Content = userMessage
        };
        _db.BotMessages.Add(userMsg);
        conversation.MessageCount++;
        conversation.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        // Build context for LLM
        var systemPrompt = await EnrichSystemPromptAsync(DefaultSystemPrompt, conversation);
        var messages = await BuildContextMessagesAsync(conversation, userMessage);

        // Stream from LLM provider
        var fullResponse = new System.Text.StringBuilder();
        var hasContent = false;

        await foreach (var chunk in _llm.StreamChatAsync(conversation.AppId, messages, systemPrompt, cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            hasContent = true;
            fullResponse.Append(chunk);
            yield return chunk;
        }

        // If no content was streamed, provide fallback
        if (!hasContent)
        {
            var fallbackMsg = "I apologize, but I couldn't generate a response. Please try again.";
            fullResponse.Append(fallbackMsg);
            yield return fallbackMsg;
        }

        // Store the assistant's full response
        var assistantMsg = new BotMessage
        {
            ConversationId = conversationId,
            Role = MessageRole.Assistant,
            Content = fullResponse.ToString()
        };
        _db.BotMessages.Add(assistantMsg);
        conversation.MessageCount++;
        conversation.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(CancellationToken.None); // Don't cancel the save
    }

    private async Task<BotMessage> ProcessCommandAsync(
        BotConversation conversation,
        string commandInput,
        CancellationToken cancellationToken)
    {
        var parts = commandInput.TrimStart('/').Split(' ', 2);
        var commandName = parts[0].ToLower();
        var args = parts.Length > 1 ? parts[1] : "";

        var responseContent = commandName switch
        {
            "help" => GenerateHelpResponse(),
            "status" => await GenerateStatusResponse(conversation.AppId),
            "campaigns" => await GenerateCampaignsResponse(conversation.AppId),
            "leads" => await GenerateLeadsResponse(conversation.AppId, args),
            _ => $"Unknown command: {commandName}. Type /help for available commands."
        };

        var assistantMsg = new BotMessage
        {
            ConversationId = conversation.Id,
            Role = MessageRole.Assistant,
            Content = responseContent
        };

        _db.BotMessages.Add(assistantMsg);
        conversation.MessageCount++;
        conversation.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        return assistantMsg;
    }

    private async Task<List<LlmMessage>> BuildContextMessagesAsync(BotConversation conversation, string currentMessage)
    {
        // Get recent messages for context
        var recentMessages = await _db.BotMessages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversation.Id)
            .OrderByDescending(m => m.CreatedAt)
            .Take(MaxContextMessages)
            .ToListAsync();

        // Reverse to chronological order
        recentMessages.Reverse();

        var messages = recentMessages.Select(m => new LlmMessage
        {
            Role = m.Role switch
            {
                MessageRole.User => "user",
                MessageRole.Assistant => "assistant",
                MessageRole.System => "system",
                _ => "user"
            },
            Content = m.Content
        }).ToList();

        // Add current message
        messages.Add(new LlmMessage { Role = "user", Content = currentMessage });

        return messages;
    }

    private async Task<string> EnrichSystemPromptAsync(string basePrompt, BotConversation conversation)
    {
        var enrichedPrompt = basePrompt;

        // Add context-specific information
        switch (conversation.Context)
        {
            case "campaign" when conversation.ContextEntityId != null:
                var campaign = await _db.Campaigns.FindAsync(conversation.ContextEntityId);
                if (campaign != null)
                {
                    enrichedPrompt += $"\n\nCurrent campaign context: {campaign.Name} (ID: {campaign.Id})";
                }
                break;

            case "lead" when conversation.ContextEntityId != null:
                var lead = await _db.Leads.FindAsync(conversation.ContextEntityId);
                if (lead != null)
                {
                    enrichedPrompt += $"\n\nCurrent lead context: {lead.Name} at {lead.Company} ({lead.Email})";
                }
                break;
        }

        // Add current date/time
        enrichedPrompt += $"\n\nCurrent date/time: {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC";

        return enrichedPrompt;
    }

    #endregion

    #region Command Responses

    private string GenerateHelpResponse()
    {
        var helpText = "**Available Commands:**\n\n";
        foreach (var category in Commands.Values.GroupBy(c => c.Category))
        {
            helpText += $"**{category.Key.ToUpper()}**\n";
            foreach (var cmd in category)
            {
                helpText += $"- `/{cmd.Name}` - {cmd.Description}\n";
            }
            helpText += "\n";
        }
        return helpText;
    }

    private async Task<string> GenerateStatusResponse(string? appId)
    {
        var totalCampaigns = await _db.Campaigns.CountAsync();
        var activeCampaigns = await _db.Campaigns.CountAsync(c => c.Status == "active");
        var totalLeads = await _db.Leads.CountAsync();

        // Get actual emails sent today from EmailLogs
        var today = DateTime.UtcNow.Date;
        var emailsSentToday = await _db.EmailLogs
            .Where(l => l.SentAt >= today && l.Status == "sent")
            .CountAsync();

        // Get LLM provider status
        var llmProvidersCount = await _db.LlmProviders.CountAsync(p => p.IsEnabled);
        var llmStatus = llmProvidersCount > 0 ? "Operational" : "No providers configured";

        return $@"**System Status**

📊 **Campaigns:** {activeCampaigns} active / {totalCampaigns} total
👥 **Leads:** {totalLeads} total
📧 **Emails Today:** {emailsSentToday}
🤖 **Bot Status:** Online
⚡ **LLM Status:** {llmStatus} ({llmProvidersCount} provider(s))

All systems operational.";
    }

    private async Task<string> GenerateCampaignsResponse(string? appId)
    {
        var campaigns = await _db.Campaigns
            .AsNoTracking()
            .Take(10)
            .Select(c => new { c.Name, c.Status, LeadCount = c.Leads.Count })
            .ToListAsync();

        if (!campaigns.Any())
            return "No campaigns found. Create your first campaign to get started!";

        var response = "**Active Campaigns:**\n\n";
        foreach (var c in campaigns)
        {
            var statusIcon = c.Status == "active" ? "🟢" : c.Status == "paused" ? "🟡" : "⚪";
            response += $"{statusIcon} **{c.Name}** ({c.Status}) - {c.LeadCount} leads\n";
        }

        return response;
    }

    private async Task<string> GenerateLeadsResponse(string? appId, string query)
    {
        var leadsQuery = _db.Leads.AsNoTracking().AsQueryable();

        if (!string.IsNullOrEmpty(query))
        {
            leadsQuery = leadsQuery.Where(l =>
                (l.FirstName != null && l.FirstName.Contains(query)) ||
                (l.LastName != null && l.LastName.Contains(query)) ||
                (l.Company != null && l.Company.Contains(query)) ||
                l.Email.Contains(query));
        }

        var leads = await leadsQuery
            .Take(10)
            .Select(l => new { l.FirstName, l.LastName, l.Company, l.Email, l.Score })
            .ToListAsync();

        if (!leads.Any())
            return string.IsNullOrEmpty(query)
                ? "No leads found."
                : $"No leads matching '{query}' found.";

        var response = $"**Leads{(string.IsNullOrEmpty(query) ? "" : $" matching '{query}'")}:**\n\n";
        foreach (var l in leads)
        {
            var scoreColor = l.Score >= 70 ? "🟢" : l.Score >= 40 ? "🟡" : "🔴";
            response += $"{scoreColor} **{l.FirstName} {l.LastName}** at {l.Company} ({l.Email}) - Score: {l.Score}\n";
        }

        return response;
    }

    #endregion

    #region Utilities

    /// <summary>
    /// Get suggested prompts for a context
    /// </summary>
    public List<string> GetSuggestedPrompts(string context)
    {
        return SuggestedPrompts.TryGetValue(context, out var prompts)
            ? prompts
            : SuggestedPrompts["general"];
    }

    /// <summary>
    /// Get available commands
    /// </summary>
    public List<BotCommand> GetCommands()
    {
        return Commands.Values.ToList();
    }

    /// <summary>
    /// Get bot status
    /// </summary>
    public async Task<BotStatus> GetStatusAsync()
    {
        var activeConversations = await _db.BotConversations
            .CountAsync(c => c.UpdatedAt > DateTime.UtcNow.AddHours(-1));

        var messagesToday = await _db.BotMessages
            .CountAsync(m => m.CreatedAt >= DateTime.UtcNow.Date);

        return new BotStatus
        {
            IsOnline = true,
            LlmStatus = "operational",
            ActiveConversations = activeConversations,
            MessagesToday = messagesToday,
            AvailableCommands = Commands.Count
        };
    }

    private static string GetDefaultTitle(string context) => context switch
    {
        "campaign" => "Campaign Discussion",
        "lead" => "Lead Analysis",
        "persona" => "Persona Settings",
        _ => "New Conversation"
    };

    private static string GenerateTitle(string firstMessage)
    {
        // Take first 50 chars or first sentence
        var title = firstMessage.Length > 50
            ? firstMessage.Substring(0, 47) + "..."
            : firstMessage;

        var sentenceEnd = title.IndexOfAny(new[] { '.', '?', '!' });
        if (sentenceEnd > 0 && sentenceEnd < 50)
            title = title.Substring(0, sentenceEnd + 1);

        return title;
    }

    private static List<BotAction> ExtractActions(string content)
    {
        var actions = new List<BotAction>();

        // Simple action detection - look for patterns like [ACTION: ...]
        var actionPattern = @"\[ACTION:\s*(\w+)(?:\s*\|\s*(.+?))?\]";
        var matches = System.Text.RegularExpressions.Regex.Matches(content, actionPattern);

        foreach (System.Text.RegularExpressions.Match match in matches)
        {
            actions.Add(new BotAction
            {
                Type = match.Groups[1].Value,
                Parameters = match.Groups.Count > 2 ? match.Groups[2].Value : null
            });
        }

        return actions;
    }

    #endregion
}

public class BotStatus
{
    public bool IsOnline { get; set; }
    public string LlmStatus { get; set; } = "";
    public int ActiveConversations { get; set; }
    public int MessagesToday { get; set; }
    public int AvailableCommands { get; set; }
}

public class BotAction
{
    public string Type { get; set; } = "";
    public string? Parameters { get; set; }
    public bool RequiresConfirmation { get; set; }
}
