using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using DevApi.Models;

namespace DevApi.Services.Llm;

/// <summary>
/// LLM provider for OpenAI API
/// </summary>
public class OpenAiLlmProvider : ILlmProvider
{
    private readonly HttpClient _httpClient;
    private readonly LlmProvider _config;
    private readonly ILogger<OpenAiLlmProvider> _logger;
    private const string BaseUrl = "https://api.openai.com/v1/";

    public string ProviderType => "openai";

    public OpenAiLlmProvider(HttpClient httpClient, LlmProvider config, string? decryptedApiKey, ILogger<OpenAiLlmProvider> logger)
    {
        _httpClient = httpClient;
        _config = config;
        _logger = logger;

        _httpClient.BaseAddress = new Uri(BaseUrl);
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
                model = request.Model ?? _config.DefaultModel ?? "gpt-4-turbo-preview",
                messages,
                temperature = request.Temperature ?? _config.Temperature,
                max_tokens = request.MaxTokens ?? _config.MaxTokens
            };

            var response = await _httpClient.PostAsJsonAsync("chat/completions", payload, cancellationToken);
            var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);

            stopwatch.Stop();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("OpenAI API error: {StatusCode} - {Content}", response.StatusCode, responseContent);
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
            _logger.LogError(ex, "OpenAI API exception");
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
            client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);

            var response = await client.GetAsync("models", cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<List<string>> GetAvailableModelsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("models", cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                var result = JsonSerializer.Deserialize<ModelsResponse>(content, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                return result?.Data?
                    .Where(m => m.Id.StartsWith("gpt-"))
                    .Select(m => m.Id)
                    .OrderByDescending(m => m)
                    .ToList() ?? GetDefaultModels();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to get models from OpenAI");
        }

        return GetDefaultModels();
    }

    private static List<string> GetDefaultModels() => new()
    {
        "gpt-4-turbo-preview",
        "gpt-4",
        "gpt-3.5-turbo"
    };
}
