using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DevApi.Models;

namespace DevApi.Services.Llm;

/// <summary>
/// LLM provider for Anthropic Claude API
/// </summary>
public class AnthropicLlmProvider : ILlmProvider
{
    private readonly HttpClient _httpClient;
    private readonly LlmProvider _config;
    private readonly ILogger<AnthropicLlmProvider> _logger;
    private const string BaseUrl = "https://api.anthropic.com/v1/";

    public string ProviderType => "anthropic";

    public AnthropicLlmProvider(HttpClient httpClient, LlmProvider config, string? decryptedApiKey, ILogger<AnthropicLlmProvider> logger)
    {
        _httpClient = httpClient;
        _config = config;
        _logger = logger;

        _httpClient.BaseAddress = new Uri(BaseUrl);
        if (!string.IsNullOrEmpty(decryptedApiKey))
        {
            _httpClient.DefaultRequestHeaders.Add("x-api-key", decryptedApiKey);
        }
        _httpClient.DefaultRequestHeaders.Add("anthropic-version", "2023-06-01");
        _httpClient.Timeout = TimeSpan.FromSeconds(config.TimeoutSeconds > 0 ? config.TimeoutSeconds : 120);
    }

    public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var messages = request.Messages.Select(m => new
            {
                role = m.Role == "user" ? "user" : "assistant",
                content = m.Content
            }).ToList();

            var payload = new
            {
                model = request.Model ?? _config.DefaultModel ?? "claude-3-sonnet-20240229",
                max_tokens = request.MaxTokens ?? _config.MaxTokens,
                system = request.SystemPrompt,
                messages,
                temperature = request.Temperature ?? _config.Temperature
            };

            var response = await _httpClient.PostAsJsonAsync("messages", payload, cancellationToken);
            var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);

            stopwatch.Stop();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Anthropic API error: {StatusCode} - {Content}", response.StatusCode, responseContent);
                return new LlmResponse
                {
                    Success = false,
                    Error = $"HTTP {(int)response.StatusCode}: {responseContent}",
                    LatencyMs = (int)stopwatch.ElapsedMilliseconds
                };
            }

            var result = JsonSerializer.Deserialize<AnthropicResponse>(responseContent, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            var textContent = result?.Content?.FirstOrDefault(c => c.Type == "text")?.Text ?? "";

            return new LlmResponse
            {
                Success = true,
                Content = textContent,
                Model = result?.Model ?? request.Model,
                PromptTokens = result?.Usage?.InputTokens ?? 0,
                CompletionTokens = result?.Usage?.OutputTokens ?? 0,
                TotalTokens = (result?.Usage?.InputTokens ?? 0) + (result?.Usage?.OutputTokens ?? 0),
                LatencyMs = (int)stopwatch.ElapsedMilliseconds,
                FinishReason = result?.StopReason
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex, "Anthropic API exception");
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
        var response = await CompleteAsync(request, cancellationToken);
        yield return response.Content ?? "";
    }

    public async Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await CompleteAsync(new LlmRequest
            {
                Messages = new List<LlmMessage> { new() { Role = "user", Content = "Say 'OK'" } },
                MaxTokens = 10
            }, cancellationToken);

            return response.Success;
        }
        catch
        {
            return false;
        }
    }

    public async Task<bool> ValidateApiKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        try
        {
            using var client = new HttpClient();
            client.BaseAddress = new Uri(BaseUrl);
            client.DefaultRequestHeaders.Add("x-api-key", apiKey);
            client.DefaultRequestHeaders.Add("anthropic-version", "2023-06-01");

            var payload = new
            {
                model = "claude-3-haiku-20240307",
                max_tokens = 5,
                messages = new[] { new { role = "user", content = "Hi" } }
            };

            var response = await client.PostAsJsonAsync("messages", payload, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public Task<List<string>> GetAvailableModelsAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new List<string>
        {
            "claude-3-opus-20240229",
            "claude-3-sonnet-20240229",
            "claude-3-haiku-20240307",
            "claude-3-5-sonnet-20241022"
        });
    }
}

internal class AnthropicResponse
{
    public string? Id { get; set; }
    public string? Model { get; set; }
    public List<AnthropicContent>? Content { get; set; }
    [JsonPropertyName("stop_reason")]
    public string? StopReason { get; set; }
    public AnthropicUsage? Usage { get; set; }
}

internal class AnthropicContent
{
    public string? Type { get; set; }
    public string? Text { get; set; }
}

internal class AnthropicUsage
{
    [JsonPropertyName("input_tokens")]
    public int InputTokens { get; set; }
    [JsonPropertyName("output_tokens")]
    public int OutputTokens { get; set; }
}
