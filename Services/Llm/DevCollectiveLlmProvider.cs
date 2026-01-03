using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DevApi.Models;

namespace DevApi.Services.Llm;

/// <summary>
/// LLM provider for Dev Collective self-hosted LLM on VPS
/// </summary>
public class DevCollectiveLlmProvider : ILlmProvider
{
    private readonly HttpClient _httpClient;
    private readonly LlmProvider _config;
    private readonly ILogger<DevCollectiveLlmProvider> _logger;

    public string ProviderType => "dev_collective";

    public DevCollectiveLlmProvider(HttpClient httpClient, LlmProvider config, string? decryptedApiKey, ILogger<DevCollectiveLlmProvider> logger)
    {
        _httpClient = httpClient;
        _config = config;
        _logger = logger;

        if (!string.IsNullOrEmpty(config.Endpoint))
        {
            _httpClient.BaseAddress = new Uri(config.Endpoint.TrimEnd('/') + "/");
        }
        // Add API key as Bearer token if provided (for authenticated VPS access)
        if (!string.IsNullOrEmpty(decryptedApiKey))
        {
            _httpClient.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", decryptedApiKey);
        }
        _httpClient.Timeout = TimeSpan.FromSeconds(config.TimeoutSeconds > 0 ? config.TimeoutSeconds : 120);
    }

    public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var messages = new List<object>();

            if (!string.IsNullOrEmpty(request.SystemPrompt))
            {
                messages.Add(new { role = "system", content = request.SystemPrompt });
            }

            foreach (var msg in request.Messages)
            {
                messages.Add(new { role = msg.Role, content = msg.Content });
            }

            var payload = new
            {
                model = request.Model ?? _config.DefaultModel ?? "default",
                messages,
                temperature = request.Temperature ?? _config.Temperature,
                max_tokens = request.MaxTokens ?? _config.MaxTokens,
                stream = false
            };

            var response = await _httpClient.PostAsJsonAsync("v1/chat/completions", payload, cancellationToken);
            var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);

            stopwatch.Stop();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Dev Collective LLM error: {StatusCode} - {Content}", response.StatusCode, responseContent);
                return new LlmResponse
                {
                    Success = false,
                    Error = $"HTTP {(int)response.StatusCode}: {responseContent}",
                    LatencyMs = (int)stopwatch.ElapsedMilliseconds
                };
            }

            var result = JsonSerializer.Deserialize<OpenAiCompatibleResponse>(responseContent, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            return new LlmResponse
            {
                Success = true,
                Content = result?.Choices?.FirstOrDefault()?.Message?.Content,
                Model = result?.Model ?? request.Model,
                PromptTokens = result?.Usage?.PromptTokens ?? 0,
                CompletionTokens = result?.Usage?.CompletionTokens ?? 0,
                TotalTokens = result?.Usage?.TotalTokens ?? 0,
                LatencyMs = (int)stopwatch.ElapsedMilliseconds,
                FinishReason = result?.Choices?.FirstOrDefault()?.FinishReason
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex, "Dev Collective LLM exception");
            return new LlmResponse
            {
                Success = false,
                Error = ex.Message,
                LatencyMs = (int)stopwatch.ElapsedMilliseconds
            };
        }
    }

    public async IAsyncEnumerable<string> StreamCompleteAsync(
        LlmRequest request,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // For now, return non-streaming response wrapped
        var response = await CompleteAsync(request, cancellationToken);
        yield return response.Content ?? "";
    }

    public async Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await CompleteAsync(new LlmRequest
            {
                Messages = new List<LlmMessage> { new() { Role = "user", Content = "Say 'OK' if you're working." } },
                MaxTokens = 10
            }, cancellationToken);

            return response.Success;
        }
        catch
        {
            return false;
        }
    }

    public Task<bool> ValidateApiKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        // Dev Collective doesn't require API key validation
        return Task.FromResult(true);
    }

    public async Task<List<string>> GetAvailableModelsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("v1/models", cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                var result = JsonSerializer.Deserialize<ModelsResponse>(content, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                return result?.Data?.Select(m => m.Id).ToList() ?? new List<string>();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to get models from Dev Collective");
        }

        return new List<string> { "default" };
    }
}

// OpenAI-compatible response classes
internal class OpenAiCompatibleResponse
{
    public string? Id { get; set; }
    public string? Model { get; set; }
    public List<Choice>? Choices { get; set; }
    public Usage? Usage { get; set; }
}

internal class Choice
{
    public int Index { get; set; }
    public MessageContent? Message { get; set; }
    [JsonPropertyName("finish_reason")]
    public string? FinishReason { get; set; }
}

internal class MessageContent
{
    public string? Role { get; set; }
    public string? Content { get; set; }
}

internal class Usage
{
    [JsonPropertyName("prompt_tokens")]
    public int PromptTokens { get; set; }
    [JsonPropertyName("completion_tokens")]
    public int CompletionTokens { get; set; }
    [JsonPropertyName("total_tokens")]
    public int TotalTokens { get; set; }
}

internal class ModelsResponse
{
    public List<ModelInfo>? Data { get; set; }
}

internal class ModelInfo
{
    public string Id { get; set; } = "";
}
