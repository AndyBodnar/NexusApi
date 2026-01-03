namespace DevApi.Services.Llm;

/// <summary>
/// Interface for LLM provider implementations
/// </summary>
public interface ILlmProvider
{
    string ProviderType { get; }

    Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken = default);
    IAsyncEnumerable<string> StreamCompleteAsync(LlmRequest request, CancellationToken cancellationToken = default);
    Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default);
    Task<bool> ValidateApiKeyAsync(string apiKey, CancellationToken cancellationToken = default);
    Task<List<string>> GetAvailableModelsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// LLM completion request
/// </summary>
public class LlmRequest
{
    public string? SystemPrompt { get; set; }
    public List<LlmMessage> Messages { get; set; } = new();
    public string? Model { get; set; }
    public double? Temperature { get; set; }
    public int? MaxTokens { get; set; }
    public string? RequestType { get; set; } // For logging: email_gen, lead_score, chat, etc.
    public string? RequestId { get; set; }
    public Dictionary<string, object>? Metadata { get; set; }
}

/// <summary>
/// Chat message for LLM
/// </summary>
public class LlmMessage
{
    public string Role { get; set; } = "user"; // system, user, assistant
    public string Content { get; set; } = "";
}

/// <summary>
/// LLM completion response
/// </summary>
public class LlmResponse
{
    public bool Success { get; set; }
    public string? Content { get; set; }
    public string? Error { get; set; }
    public string? Model { get; set; }
    public int PromptTokens { get; set; }
    public int CompletionTokens { get; set; }
    public int TotalTokens { get; set; }
    public int LatencyMs { get; set; }
    public string? FinishReason { get; set; }
}
