using DevApi.Data;
using DevApi.Models;
using DevApi.Services.Security;
using Microsoft.EntityFrameworkCore;

namespace DevApi.Services.Llm;

/// <summary>
/// Routes LLM requests to the appropriate provider with fallback support
/// </summary>
public class LlmRouterService
{
    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<LlmRouterService> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly IEncryptionService _encryption;

    public LlmRouterService(
        AppDbContext db,
        IHttpClientFactory httpClientFactory,
        ILogger<LlmRouterService> logger,
        ILoggerFactory loggerFactory,
        IEncryptionService encryption)
    {
        _db = db;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _loggerFactory = loggerFactory;
        _encryption = encryption;
    }

    /// <summary>
    /// Send a completion request, routing to the best available provider
    /// </summary>
    public async Task<LlmResponse> CompleteAsync(string? appId, LlmRequest request, CancellationToken cancellationToken = default)
    {
        var providers = await GetEnabledProvidersAsync(appId);

        if (!providers.Any())
        {
            return new LlmResponse
            {
                Success = false,
                Error = "No LLM providers configured or enabled"
            };
        }

        // Security: Process all user messages for injection and PII
        var allMaskMaps = new List<Dictionary<string, string>>();
        foreach (var message in request.Messages.Where(m => m.Role == "user"))
        {
            var (isSafe, sanitizedContent, maskMap, warning) = LlmSecurityService.ProcessSecureInput(message.Content);

            if (!isSafe)
            {
                _logger.LogWarning("Prompt injection detected: {Warning}", warning);
                return new LlmResponse
                {
                    Success = false,
                    Error = "Request blocked: potentially malicious content detected"
                };
            }

            // Apply sanitization and PII masking
            message.Content = sanitizedContent;
            allMaskMaps.Add(maskMap);
        }

        LlmResponse? lastResponse = null;

        foreach (var providerConfig in providers)
        {
            try
            {
                var provider = CreateProvider(providerConfig);
                var response = await provider.CompleteAsync(request, cancellationToken);

                // Log usage
                await LogUsageAsync(appId, providerConfig, request, response);

                if (response.Success)
                {
                    // Update last success time
                    providerConfig.LastSuccessAt = DateTime.UtcNow;
                    await _db.SaveChangesAsync(cancellationToken);

                    return response;
                }

                lastResponse = response;

                // Update error info
                providerConfig.LastErrorAt = DateTime.UtcNow;
                providerConfig.LastError = response.Error;
                await _db.SaveChangesAsync(cancellationToken);

                // Check if fallback is enabled
                if (!providerConfig.UseFallback)
                {
                    break;
                }

                // Wait before trying next provider
                if (providerConfig.FallbackDelayMs > 0)
                {
                    await Task.Delay(providerConfig.FallbackDelayMs, cancellationToken);
                }

                _logger.LogWarning("Provider {Provider} failed, trying next: {Error}",
                    providerConfig.ProviderType, response.Error);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Provider {Provider} threw exception", providerConfig.ProviderType);

                providerConfig.LastErrorAt = DateTime.UtcNow;
                providerConfig.LastError = ex.Message;
                await _db.SaveChangesAsync(cancellationToken);

                lastResponse = new LlmResponse
                {
                    Success = false,
                    Error = ex.Message
                };

                if (!providerConfig.UseFallback)
                {
                    break;
                }
            }
        }

        return lastResponse ?? new LlmResponse
        {
            Success = false,
            Error = "All providers failed"
        };
    }

    /// <summary>
    /// Generate an email using the LLM
    /// </summary>
    public async Task<string?> GenerateEmailAsync(
        string? appId,
        string leadName,
        string leadTitle,
        string leadCompany,
        string personaName,
        string personaTone,
        string campaignContext,
        CancellationToken cancellationToken = default)
    {
        var template = await GetPromptTemplateAsync(appId, PromptTypes.Email);

        var systemPrompt = template?.Template ?? GetDefaultEmailPrompt();

        var userPrompt = $@"Generate a personalized outreach email for:
- Lead: {leadName}, {leadTitle} at {leadCompany}
- Sending as: {personaName}
- Tone: {personaTone}
- Campaign context: {campaignContext}

Write only the email body, no subject line.";

        var response = await CompleteAsync(appId, new LlmRequest
        {
            SystemPrompt = systemPrompt,
            Messages = new List<LlmMessage> { new() { Role = "user", Content = userPrompt } },
            RequestType = PromptTypes.Email,
            Temperature = 0.7
        }, cancellationToken);

        return response.Success ? response.Content : null;
    }

    /// <summary>
    /// Score a lead using AI analysis
    /// </summary>
    public async Task<int> ScoreLeadAsync(
        string? appId,
        string leadInfo,
        string idealCustomerProfile,
        CancellationToken cancellationToken = default)
    {
        var template = await GetPromptTemplateAsync(appId, PromptTypes.LeadScore);

        var systemPrompt = template?.Template ?? GetDefaultScorePrompt();

        var userPrompt = $@"Score this lead from 0-100 based on fit with our ideal customer profile.

Lead information:
{leadInfo}

Ideal Customer Profile:
{idealCustomerProfile}

Respond with ONLY a number between 0 and 100.";

        var response = await CompleteAsync(appId, new LlmRequest
        {
            SystemPrompt = systemPrompt,
            Messages = new List<LlmMessage> { new() { Role = "user", Content = userPrompt } },
            RequestType = PromptTypes.LeadScore,
            Temperature = 0.3,
            MaxTokens = 10
        }, cancellationToken);

        if (response.Success && int.TryParse(response.Content?.Trim(), out var score))
        {
            return Math.Clamp(score, 0, 100);
        }

        return 50; // Default score
    }

    /// <summary>
    /// Generate a response to an incoming message
    /// </summary>
    public async Task<string?> GenerateResponseAsync(
        string? appId,
        string incomingMessage,
        string conversationHistory,
        string personaContext,
        CancellationToken cancellationToken = default)
    {
        var template = await GetPromptTemplateAsync(appId, PromptTypes.Respond);

        var systemPrompt = template?.Template ?? GetDefaultRespondPrompt();
        systemPrompt = systemPrompt.Replace("{{persona_context}}", personaContext);

        var userPrompt = $@"Previous conversation:
{conversationHistory}

New message received:
{incomingMessage}

Generate an appropriate response.";

        var response = await CompleteAsync(appId, new LlmRequest
        {
            SystemPrompt = systemPrompt,
            Messages = new List<LlmMessage> { new() { Role = "user", Content = userPrompt } },
            RequestType = PromptTypes.Respond,
            Temperature = 0.7
        }, cancellationToken);

        return response.Success ? response.Content : null;
    }

    /// <summary>
    /// Chat with the bot
    /// </summary>
    public async Task<string?> ChatAsync(
        string? appId,
        List<LlmMessage> messages,
        string? systemPrompt = null,
        CancellationToken cancellationToken = default)
    {
        var response = await CompleteAsync(appId, new LlmRequest
        {
            SystemPrompt = systemPrompt ?? "You are a helpful AI assistant for a sales automation platform.",
            Messages = messages,
            RequestType = PromptTypes.Chat
        }, cancellationToken);

        return response.Success ? response.Content : null;
    }

    /// <summary>
    /// Test a specific provider
    /// </summary>
    public async Task<bool> TestProviderAsync(string providerId, CancellationToken cancellationToken = default)
    {
        var config = await _db.LlmProviders.FindAsync(new object[] { providerId }, cancellationToken);
        if (config == null) return false;

        var provider = CreateProvider(config);
        return await provider.TestConnectionAsync(cancellationToken);
    }

    /// <summary>
    /// Validate an API key for a provider type
    /// </summary>
    public async Task<bool> ValidateApiKeyAsync(string providerType, string apiKey, CancellationToken cancellationToken = default)
    {
        var dummyConfig = new LlmProvider
        {
            ProviderType = providerType,
            ApiKeyEncrypted = apiKey
        };

        var provider = CreateProvider(dummyConfig);
        return await provider.ValidateApiKeyAsync(apiKey, cancellationToken);
    }

    /// <summary>
    /// Get available models for a provider
    /// </summary>
    public async Task<List<string>> GetModelsAsync(string providerId, CancellationToken cancellationToken = default)
    {
        var config = await _db.LlmProviders.FindAsync(new object[] { providerId }, cancellationToken);
        if (config == null) return new List<string>();

        var provider = CreateProvider(config);
        return await provider.GetAvailableModelsAsync(cancellationToken);
    }

    private async Task<List<LlmProvider>> GetEnabledProvidersAsync(string? appId)
    {
        // Get app-specific providers first, then global providers
        var providers = await _db.LlmProviders
            .Where(p => p.IsEnabled && (p.AppId == appId || p.AppId == null))
            .OrderBy(p => p.AppId == null ? 1 : 0) // App-specific first
            .ThenBy(p => p.Priority)
            .ToListAsync();

        return providers;
    }

    private ILlmProvider CreateProvider(LlmProvider config)
    {
        var httpClient = _httpClientFactory.CreateClient();

        // Decrypt the API key if encrypted
        string? decryptedApiKey = null;
        if (!string.IsNullOrEmpty(config.ApiKeyEncrypted))
        {
            if (_encryption.TryDecrypt(config.ApiKeyEncrypted, out var plainKey))
            {
                decryptedApiKey = plainKey;
            }
            else
            {
                // Fallback for unencrypted legacy data
                decryptedApiKey = config.ApiKeyEncrypted;
            }
        }

        return config.ProviderType.ToLower() switch
        {
            "ollama" => new OllamaLlmProvider(httpClient, config, decryptedApiKey,
                _loggerFactory.CreateLogger<OllamaLlmProvider>()),
            "dev_collective" => new DevCollectiveLlmProvider(httpClient, config, decryptedApiKey,
                _loggerFactory.CreateLogger<DevCollectiveLlmProvider>()),
            "anthropic" => new AnthropicLlmProvider(httpClient, config, decryptedApiKey,
                _loggerFactory.CreateLogger<AnthropicLlmProvider>()),
            "openai" => new OpenAiLlmProvider(httpClient, config, decryptedApiKey,
                _loggerFactory.CreateLogger<OpenAiLlmProvider>()),
            _ => throw new ArgumentException($"Unknown provider type: {config.ProviderType}")
        };
    }

    private async Task LogUsageAsync(string? appId, LlmProvider provider, LlmRequest request, LlmResponse response)
    {
        var log = new LlmUsageLog
        {
            AppId = appId,
            ProviderId = provider.Id,
            ProviderType = provider.ProviderType,
            Model = response.Model ?? provider.DefaultModel,
            PromptTokens = response.PromptTokens,
            CompletionTokens = response.CompletionTokens,
            TotalTokens = response.TotalTokens,
            LatencyMs = response.LatencyMs,
            Success = response.Success,
            ErrorMessage = response.Error,
            RequestType = request.RequestType,
            RequestId = request.RequestId,
            CostUsd = CalculateCost(provider.ProviderType, response)
        };

        _db.LlmUsageLogs.Add(log);
        await _db.SaveChangesAsync();
    }

    private static decimal? CalculateCost(string providerType, LlmResponse response)
    {
        if (!response.Success || response.TotalTokens == 0) return null;

        // Rough cost estimates per 1K tokens
        var costPer1K = providerType.ToLower() switch
        {
            "anthropic" => 0.015m, // Claude 3 Sonnet average
            "openai" => 0.01m, // GPT-4 Turbo average
            "ollama" => 0m, // Self-hosted on VPS, no cost
            "dev_collective" => 0m, // Self-hosted, no cost
            _ => 0m
        };

        return (response.TotalTokens / 1000m) * costPer1K;
    }

    /// <summary>
    /// Stream a chat completion response
    /// </summary>
    public async IAsyncEnumerable<string> StreamChatAsync(
        string? appId,
        List<LlmMessage> messages,
        string? systemPrompt = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var providers = await GetEnabledProvidersAsync(appId);

        if (!providers.Any())
        {
            yield return "[Error: No LLM providers configured]";
            yield break;
        }

        var config = providers.First();
        var provider = CreateProvider(config);

        var request = new LlmRequest
        {
            SystemPrompt = systemPrompt ?? "You are a helpful AI assistant for a sales automation platform.",
            Messages = messages,
            RequestType = PromptTypes.Chat
        };

        await foreach (var chunk in provider.StreamCompleteAsync(request, cancellationToken))
        {
            yield return chunk;
        }
    }

    private async Task<PromptTemplate?> GetPromptTemplateAsync(string? appId, string type)
    {
        return await _db.PromptTemplates
            .AsNoTracking()
            .Where(t => t.IsActive && t.Type == type && (t.AppId == appId || t.AppId == null))
            .OrderBy(t => t.AppId == null ? 1 : 0) // App-specific first
            .FirstOrDefaultAsync();
    }

    private static string GetDefaultEmailPrompt() => @"You are a professional sales development representative.
Write personalized, authentic outreach emails that:
- Are concise and respectful of the recipient's time
- Focus on value, not features
- Include a clear but soft call-to-action
- Sound human, not robotic
- Avoid spam trigger words

Do not include subject lines unless asked.";

    private static string GetDefaultScorePrompt() => @"You are a lead scoring expert.
Evaluate leads based on:
- Job title relevance
- Company size and industry fit
- Likelihood of having budget and authority
- Timing indicators

Be objective and consistent in scoring.";

    private static string GetDefaultRespondPrompt() => @"You are a helpful sales professional.
{{persona_context}}

Respond naturally and helpfully to continue the conversation.
Keep responses concise and focused on moving toward a meeting or next step.
Be professional but personable.";
}
