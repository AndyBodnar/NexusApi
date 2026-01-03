using System.Diagnostics;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DevApi.Models;

namespace DevApi.Services.Llm;

/// <summary>
/// LLM provider for Ollama (self-hosted)
/// Endpoint must be configured in LlmProvider.Endpoint
/// Models: nous-hermes2:10.7b, dolphin-mistral:latest, tinyllama:latest
/// </summary>
public class OllamaLlmProvider : ILlmProvider
{
    private readonly HttpClient _httpClient;
    private readonly LlmProvider _config;
    private readonly ILogger<OllamaLlmProvider> _logger;

    private const string DEFAULT_MODEL = "dolphin-mistral:latest";

    public string ProviderType => "ollama";

    public OllamaLlmProvider(HttpClient httpClient, LlmProvider config, string? decryptedApiKey, ILogger<OllamaLlmProvider> logger)
    {
        _httpClient = httpClient;
        _config = config;
        _logger = logger;

        // Endpoint must be configured - no hardcoded default
        if (string.IsNullOrWhiteSpace(config.Endpoint))
        {
            throw new InvalidOperationException(
                "Ollama endpoint must be configured in LlmProvider.Endpoint. " +
                "Set the Ollama server URL (e.g., http://localhost:11434).");
        }

        _httpClient.BaseAddress = new Uri(config.Endpoint.TrimEnd('/') + "/");
        // Add API key as Bearer token if provided (for authenticated Ollama instances)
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
            var messages = new List<OllamaMessage>();

            if (!string.IsNullOrEmpty(request.SystemPrompt))
            {
                messages.Add(new OllamaMessage { Role = "system", Content = request.SystemPrompt });
            }

            foreach (var msg in request.Messages)
            {
                messages.Add(new OllamaMessage { Role = msg.Role, Content = msg.Content });
            }

            var model = request.Model ?? _config.DefaultModel ?? DEFAULT_MODEL;

            var payload = new OllamaChatRequest
            {
                Model = model,
                Messages = messages,
                Stream = false,
                Options = new OllamaOptions
                {
                    Temperature = request.Temperature ?? _config.Temperature,
                    NumPredict = request.MaxTokens ?? _config.MaxTokens
                }
            };

            _logger.LogDebug("Ollama request to {Model}: {MessageCount} messages", model, messages.Count);

            var response = await _httpClient.PostAsJsonAsync("api/chat", payload, cancellationToken);
            var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);

            stopwatch.Stop();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Ollama error: {StatusCode} - {Content}", response.StatusCode, responseContent);
                return new LlmResponse
                {
                    Success = false,
                    Error = $"HTTP {(int)response.StatusCode}: {responseContent}",
                    LatencyMs = (int)stopwatch.ElapsedMilliseconds
                };
            }

            var result = JsonSerializer.Deserialize<OllamaChatResponse>(responseContent, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (result == null)
            {
                return new LlmResponse
                {
                    Success = false,
                    Error = "Failed to parse Ollama response",
                    LatencyMs = (int)stopwatch.ElapsedMilliseconds
                };
            }

            // Estimate tokens (Ollama doesn't always return exact counts)
            var promptTokens = result.PromptEvalCount > 0 ? result.PromptEvalCount : EstimateTokens(messages);
            var completionTokens = result.EvalCount > 0 ? result.EvalCount : EstimateTokens(result.Message?.Content);

            return new LlmResponse
            {
                Success = true,
                Content = result.Message?.Content,
                Model = result.Model ?? model,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                TotalTokens = promptTokens + completionTokens,
                LatencyMs = (int)stopwatch.ElapsedMilliseconds,
                FinishReason = result.Done ? "stop" : "incomplete"
            };
        }
        catch (TaskCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex, "Ollama exception");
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
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var messages = new List<OllamaMessage>();

        if (!string.IsNullOrEmpty(request.SystemPrompt))
        {
            messages.Add(new OllamaMessage { Role = "system", Content = request.SystemPrompt });
        }

        foreach (var msg in request.Messages)
        {
            messages.Add(new OllamaMessage { Role = msg.Role, Content = msg.Content });
        }

        var model = request.Model ?? _config.DefaultModel ?? DEFAULT_MODEL;

        var payload = new OllamaChatRequest
        {
            Model = model,
            Messages = messages,
            Stream = true,
            Options = new OllamaOptions
            {
                Temperature = request.Temperature ?? _config.Temperature,
                NumPredict = request.MaxTokens ?? _config.MaxTokens
            }
        };

        var json = JsonSerializer.Serialize(payload);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var requestMessage = new HttpRequestMessage(HttpMethod.Post, "api/chat") { Content = content };
        using var response = await _httpClient.SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Ollama stream error: {StatusCode} - {Error}", response.StatusCode, error);
            yield break;
        }

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);

        while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (string.IsNullOrEmpty(line)) continue;

            OllamaChatResponse? chunk;
            try
            {
                chunk = JsonSerializer.Deserialize<OllamaChatResponse>(line, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }
            catch
            {
                continue;
            }

            if (chunk?.Message?.Content != null)
            {
                yield return chunk.Message.Content;
            }

            if (chunk?.Done == true)
            {
                break;
            }
        }
    }

    public async Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            // Simple health check - Ollama returns "Ollama is running" at root
            var response = await _httpClient.GetAsync("", cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                return content.Contains("Ollama", StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama connection test failed");
            return false;
        }
    }

    public Task<bool> ValidateApiKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        // Ollama doesn't require API key
        return Task.FromResult(true);
    }

    public async Task<List<string>> GetAvailableModelsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("api/tags", cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                var result = JsonSerializer.Deserialize<OllamaTagsResponse>(content, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                return result?.Models?.Select(m => m.Name).ToList() ?? new List<string>();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to get models from Ollama");
        }

        // Return known models as fallback
        return new List<string> { "nous-hermes2:10.7b", "dolphin-mistral:latest", "tinyllama:latest" };
    }

    private static int EstimateTokens(List<OllamaMessage> messages)
    {
        return messages.Sum(m => EstimateTokens(m.Content));
    }

    private static int EstimateTokens(string? text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        // Rough estimate: ~4 characters per token
        return text.Length / 4;
    }
}

#region Ollama API Models

internal class OllamaChatRequest
{
    [JsonPropertyName("model")]
    public string Model { get; set; } = "";

    [JsonPropertyName("messages")]
    public List<OllamaMessage> Messages { get; set; } = new();

    [JsonPropertyName("stream")]
    public bool Stream { get; set; } = false;

    [JsonPropertyName("options")]
    public OllamaOptions? Options { get; set; }
}

internal class OllamaMessage
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = "";

    [JsonPropertyName("content")]
    public string Content { get; set; } = "";
}

internal class OllamaOptions
{
    [JsonPropertyName("temperature")]
    public double Temperature { get; set; } = 0.7;

    [JsonPropertyName("num_predict")]
    public int NumPredict { get; set; } = 2048;

    [JsonPropertyName("top_p")]
    public double? TopP { get; set; }

    [JsonPropertyName("top_k")]
    public int? TopK { get; set; }
}

internal class OllamaChatResponse
{
    [JsonPropertyName("model")]
    public string? Model { get; set; }

    [JsonPropertyName("message")]
    public OllamaMessage? Message { get; set; }

    [JsonPropertyName("done")]
    public bool Done { get; set; }

    [JsonPropertyName("total_duration")]
    public long TotalDuration { get; set; }

    [JsonPropertyName("prompt_eval_count")]
    public int PromptEvalCount { get; set; }

    [JsonPropertyName("eval_count")]
    public int EvalCount { get; set; }
}

internal class OllamaTagsResponse
{
    [JsonPropertyName("models")]
    public List<OllamaModelInfo>? Models { get; set; }
}

internal class OllamaModelInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("modified_at")]
    public string? ModifiedAt { get; set; }
}

#endregion
