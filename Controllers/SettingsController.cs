using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.Models;
using DevApi.Services.Llm;
using DevApi.Services.Security;

namespace DevApi.Controllers;

[ApiController]
[Route("api/settings")]
[Authorize(Roles = "super_admin")]
public class SettingsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly LlmRouterService _llmRouter;
    private readonly IEncryptionService _encryption;
    private readonly ILogger<SettingsController> _logger;

    public SettingsController(
        AppDbContext db,
        LlmRouterService llmRouter,
        IEncryptionService encryption,
        ILogger<SettingsController> logger)
    {
        _db = db;
        _llmRouter = llmRouter;
        _encryption = encryption;
        _logger = logger;
    }

    #region LLM Providers

    /// <summary>
    /// Get all LLM providers (global and app-specific)
    /// </summary>
    [HttpGet("llm")]
    public async Task<IActionResult> GetLlmProviders([FromQuery] string? appId = null)
    {
        var query = _db.LlmProviders.AsQueryable();

        if (!string.IsNullOrEmpty(appId))
        {
            query = query.Where(p => p.AppId == appId || p.AppId == null);
        }

        var providers = await query
            .OrderBy(p => p.AppId == null ? 1 : 0)
            .ThenBy(p => p.Priority)
            .Select(p => new LlmProviderDto
            {
                Id = p.Id,
                AppId = p.AppId,
                ProviderType = p.ProviderType,
                Name = p.Name,
                IsEnabled = p.IsEnabled,
                Priority = p.Priority,
                HasApiKey = !string.IsNullOrEmpty(p.ApiKeyEncrypted),
                Endpoint = p.Endpoint,
                DefaultModel = p.DefaultModel,
                Temperature = p.Temperature,
                MaxTokens = p.MaxTokens,
                TimeoutSeconds = p.TimeoutSeconds,
                RetryAttempts = p.RetryAttempts,
                UseFallback = p.UseFallback,
                FallbackDelayMs = p.FallbackDelayMs,
                LastSuccessAt = p.LastSuccessAt,
                LastErrorAt = p.LastErrorAt,
                LastError = p.LastError,
                CreatedAt = p.CreatedAt,
                UpdatedAt = p.UpdatedAt
            })
            .ToListAsync();

        return Ok(providers);
    }

    /// <summary>
    /// Get single LLM provider
    /// </summary>
    [HttpGet("llm/{id}")]
    public async Task<IActionResult> GetLlmProvider(string id)
    {
        var provider = await _db.LlmProviders.FindAsync(id);
        if (provider == null) return NotFound();

        return Ok(new LlmProviderDto
        {
            Id = provider.Id,
            AppId = provider.AppId,
            ProviderType = provider.ProviderType,
            Name = provider.Name,
            IsEnabled = provider.IsEnabled,
            Priority = provider.Priority,
            HasApiKey = !string.IsNullOrEmpty(provider.ApiKeyEncrypted),
            Endpoint = provider.Endpoint,
            DefaultModel = provider.DefaultModel,
            Temperature = provider.Temperature,
            MaxTokens = provider.MaxTokens,
            TimeoutSeconds = provider.TimeoutSeconds,
            RetryAttempts = provider.RetryAttempts,
            UseFallback = provider.UseFallback,
            FallbackDelayMs = provider.FallbackDelayMs,
            LastSuccessAt = provider.LastSuccessAt,
            LastErrorAt = provider.LastErrorAt,
            LastError = provider.LastError,
            CreatedAt = provider.CreatedAt,
            UpdatedAt = provider.UpdatedAt
        });
    }

    /// <summary>
    /// Create LLM provider
    /// </summary>
    [HttpPost("llm")]
    public async Task<IActionResult> CreateLlmProvider([FromBody] CreateLlmProviderRequest request)
    {
        // Encrypt the API key if provided
        string? encryptedApiKey = null;
        if (!string.IsNullOrEmpty(request.ApiKey))
        {
            encryptedApiKey = _encryption.Encrypt(request.ApiKey);
        }

        var provider = new LlmProvider
        {
            AppId = request.AppId,
            ProviderType = request.ProviderType,
            Name = request.Name ?? GetDefaultName(request.ProviderType),
            IsEnabled = request.IsEnabled,
            Priority = request.Priority,
            ApiKeyEncrypted = encryptedApiKey,
            Endpoint = request.Endpoint,
            DefaultModel = request.DefaultModel,
            Temperature = request.Temperature ?? 0.7,
            MaxTokens = request.MaxTokens ?? 2000,
            TimeoutSeconds = request.TimeoutSeconds ?? 30,
            RetryAttempts = request.RetryAttempts ?? 3,
            UseFallback = request.UseFallback ?? true,
            FallbackDelayMs = request.FallbackDelayMs ?? 1000
        };

        _db.LlmProviders.Add(provider);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetLlmProvider), new { id = provider.Id }, new LlmProviderDto
        {
            Id = provider.Id,
            AppId = provider.AppId,
            ProviderType = provider.ProviderType,
            Name = provider.Name,
            IsEnabled = provider.IsEnabled,
            Priority = provider.Priority,
            HasApiKey = !string.IsNullOrEmpty(provider.ApiKeyEncrypted),
            Endpoint = provider.Endpoint,
            DefaultModel = provider.DefaultModel,
            Temperature = provider.Temperature,
            MaxTokens = provider.MaxTokens,
            TimeoutSeconds = provider.TimeoutSeconds,
            CreatedAt = provider.CreatedAt
        });
    }

    /// <summary>
    /// Update LLM provider
    /// </summary>
    [HttpPut("llm/{id}")]
    public async Task<IActionResult> UpdateLlmProvider(string id, [FromBody] UpdateLlmProviderRequest request)
    {
        var provider = await _db.LlmProviders.FindAsync(id);
        if (provider == null) return NotFound();

        if (request.Name != null) provider.Name = request.Name;
        if (request.IsEnabled.HasValue) provider.IsEnabled = request.IsEnabled.Value;
        if (request.Priority.HasValue) provider.Priority = request.Priority.Value;
        if (request.ApiKey != null) provider.ApiKeyEncrypted = _encryption.Encrypt(request.ApiKey);
        if (request.Endpoint != null) provider.Endpoint = request.Endpoint;
        if (request.DefaultModel != null) provider.DefaultModel = request.DefaultModel;
        if (request.Temperature.HasValue) provider.Temperature = request.Temperature.Value;
        if (request.MaxTokens.HasValue) provider.MaxTokens = request.MaxTokens.Value;
        if (request.TimeoutSeconds.HasValue) provider.TimeoutSeconds = request.TimeoutSeconds.Value;
        if (request.RetryAttempts.HasValue) provider.RetryAttempts = request.RetryAttempts.Value;
        if (request.UseFallback.HasValue) provider.UseFallback = request.UseFallback.Value;
        if (request.FallbackDelayMs.HasValue) provider.FallbackDelayMs = request.FallbackDelayMs.Value;

        provider.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(new LlmProviderDto
        {
            Id = provider.Id,
            AppId = provider.AppId,
            ProviderType = provider.ProviderType,
            Name = provider.Name,
            IsEnabled = provider.IsEnabled,
            Priority = provider.Priority,
            HasApiKey = !string.IsNullOrEmpty(provider.ApiKeyEncrypted),
            Endpoint = provider.Endpoint,
            DefaultModel = provider.DefaultModel,
            Temperature = provider.Temperature,
            MaxTokens = provider.MaxTokens,
            TimeoutSeconds = provider.TimeoutSeconds,
            UpdatedAt = provider.UpdatedAt
        });
    }

    /// <summary>
    /// Delete LLM provider
    /// </summary>
    [HttpDelete("llm/{id}")]
    public async Task<IActionResult> DeleteLlmProvider(string id)
    {
        var provider = await _db.LlmProviders.FindAsync(id);
        if (provider == null) return NotFound();

        _db.LlmProviders.Remove(provider);
        await _db.SaveChangesAsync();

        return NoContent();
    }

    /// <summary>
    /// Test LLM provider connection
    /// </summary>
    [HttpPost("llm/{id}/test")]
    public async Task<IActionResult> TestLlmProvider(string id)
    {
        var success = await _llmRouter.TestProviderAsync(id);

        return Ok(new { success, testedAt = DateTime.UtcNow });
    }

    /// <summary>
    /// Validate API key for a provider type
    /// </summary>
    [HttpPost("llm/validate-key")]
    public async Task<IActionResult> ValidateApiKey([FromBody] ValidateApiKeyRequest request)
    {
        var valid = await _llmRouter.ValidateApiKeyAsync(request.ProviderType, request.ApiKey);

        return Ok(new { valid });
    }

    /// <summary>
    /// Get available models for a provider
    /// </summary>
    [HttpGet("llm/{id}/models")]
    public async Task<IActionResult> GetLlmModels(string id)
    {
        var models = await _llmRouter.GetModelsAsync(id);

        return Ok(new { models });
    }

    /// <summary>
    /// Update provider priority order
    /// </summary>
    [HttpPut("llm/priority")]
    public async Task<IActionResult> UpdatePriority([FromBody] UpdatePriorityRequest request)
    {
        for (int i = 0; i < request.ProviderIds.Count; i++)
        {
            var provider = await _db.LlmProviders.FindAsync(request.ProviderIds[i]);
            if (provider != null)
            {
                provider.Priority = i;
                provider.UpdatedAt = DateTime.UtcNow;
            }
        }

        await _db.SaveChangesAsync();

        return Ok(new { success = true });
    }

    /// <summary>
    /// Get LLM usage statistics
    /// </summary>
    [HttpGet("llm/usage")]
    public async Task<IActionResult> GetLlmUsage(
        [FromQuery] string? appId = null,
        [FromQuery] string? providerId = null,
        [FromQuery] DateTime? startDate = null,
        [FromQuery] DateTime? endDate = null)
    {
        var query = _db.LlmUsageLogs.AsQueryable();

        if (!string.IsNullOrEmpty(appId))
            query = query.Where(l => l.AppId == appId);
        if (!string.IsNullOrEmpty(providerId))
            query = query.Where(l => l.ProviderId == providerId);
        if (startDate.HasValue)
            query = query.Where(l => l.CreatedAt >= startDate.Value);
        if (endDate.HasValue)
            query = query.Where(l => l.CreatedAt <= endDate.Value);

        var totalRequests = await query.CountAsync();
        var successfulRequests = await query.CountAsync(l => l.Success);
        var totalTokens = await query.SumAsync(l => l.TotalTokens);
        var totalCost = await query.SumAsync(l => l.CostUsd ?? 0);
        var avgLatency = await query.AverageAsync(l => (double?)l.LatencyMs) ?? 0;

        var byProvider = await query
            .GroupBy(l => l.ProviderType)
            .Select(g => new
            {
                Provider = g.Key,
                Requests = g.Count(),
                Successful = g.Count(l => l.Success),
                Tokens = g.Sum(l => l.TotalTokens),
                Cost = g.Sum(l => l.CostUsd ?? 0),
                AvgLatency = g.Average(l => l.LatencyMs)
            })
            .ToListAsync();

        var byRequestType = await query
            .GroupBy(l => l.RequestType)
            .Select(g => new
            {
                Type = g.Key,
                Requests = g.Count(),
                Tokens = g.Sum(l => l.TotalTokens)
            })
            .ToListAsync();

        return Ok(new
        {
            summary = new
            {
                totalRequests,
                successfulRequests,
                successRate = totalRequests > 0 ? (double)successfulRequests / totalRequests * 100 : 0,
                totalTokens,
                totalCost,
                avgLatency
            },
            byProvider,
            byRequestType
        });
    }

    #endregion

    #region Prompt Templates

    /// <summary>
    /// Get all prompt templates
    /// </summary>
    [HttpGet("prompts")]
    public async Task<IActionResult> GetPromptTemplates([FromQuery] string? appId = null, [FromQuery] string? type = null)
    {
        var query = _db.PromptTemplates.AsQueryable();

        if (!string.IsNullOrEmpty(appId))
            query = query.Where(t => t.AppId == appId || t.AppId == null);
        if (!string.IsNullOrEmpty(type))
            query = query.Where(t => t.Type == type);

        var templates = await query
            .OrderBy(t => t.AppId == null ? 1 : 0)
            .ThenBy(t => t.Type)
            .ThenBy(t => t.Name)
            .ToListAsync();

        return Ok(templates);
    }

    /// <summary>
    /// Create prompt template
    /// </summary>
    [HttpPost("prompts")]
    public async Task<IActionResult> CreatePromptTemplate([FromBody] CreatePromptTemplateRequest request)
    {
        var template = new PromptTemplate
        {
            AppId = request.AppId,
            Name = request.Name,
            Type = request.Type,
            Template = request.Template,
            Variables = request.Variables,
            Description = request.Description,
            IsDefault = request.IsDefault
        };

        _db.PromptTemplates.Add(template);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetPromptTemplates), new { }, template);
    }

    /// <summary>
    /// Update prompt template
    /// </summary>
    [HttpPut("prompts/{id}")]
    public async Task<IActionResult> UpdatePromptTemplate(string id, [FromBody] UpdatePromptTemplateRequest request)
    {
        var template = await _db.PromptTemplates.FindAsync(id);
        if (template == null) return NotFound();

        if (request.Name != null) template.Name = request.Name;
        if (request.Template != null) template.Template = request.Template;
        if (request.Variables != null) template.Variables = request.Variables;
        if (request.Description != null) template.Description = request.Description;
        if (request.IsDefault.HasValue) template.IsDefault = request.IsDefault.Value;
        if (request.IsActive.HasValue) template.IsActive = request.IsActive.Value;

        template.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(template);
    }

    /// <summary>
    /// Delete prompt template
    /// </summary>
    [HttpDelete("prompts/{id}")]
    public async Task<IActionResult> DeletePromptTemplate(string id)
    {
        var template = await _db.PromptTemplates.FindAsync(id);
        if (template == null) return NotFound();

        _db.PromptTemplates.Remove(template);
        await _db.SaveChangesAsync();

        return NoContent();
    }

    #endregion

    private static string GetDefaultName(string providerType) => providerType.ToLower() switch
    {
        "dev_collective" => "Dev Collective LLM",
        "anthropic" => "Anthropic Claude",
        "openai" => "OpenAI GPT",
        _ => providerType
    };
}

#region DTOs

public class LlmProviderDto
{
    public string Id { get; set; } = "";
    public string? AppId { get; set; }
    public string ProviderType { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsEnabled { get; set; }
    public int Priority { get; set; }
    public bool HasApiKey { get; set; }
    public string? Endpoint { get; set; }
    public string? DefaultModel { get; set; }
    public double Temperature { get; set; }
    public int MaxTokens { get; set; }
    public int TimeoutSeconds { get; set; }
    public int RetryAttempts { get; set; }
    public bool UseFallback { get; set; }
    public int FallbackDelayMs { get; set; }
    public DateTime? LastSuccessAt { get; set; }
    public DateTime? LastErrorAt { get; set; }
    public string? LastError { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public record CreateLlmProviderRequest(
    string? AppId,
    string ProviderType,
    string? Name,
    bool IsEnabled,
    int Priority,
    string? ApiKey,
    string? Endpoint,
    string? DefaultModel,
    double? Temperature,
    int? MaxTokens,
    int? TimeoutSeconds,
    int? RetryAttempts,
    bool? UseFallback,
    int? FallbackDelayMs
);

public record UpdateLlmProviderRequest(
    string? Name,
    bool? IsEnabled,
    int? Priority,
    string? ApiKey,
    string? Endpoint,
    string? DefaultModel,
    double? Temperature,
    int? MaxTokens,
    int? TimeoutSeconds,
    int? RetryAttempts,
    bool? UseFallback,
    int? FallbackDelayMs
);

public record ValidateApiKeyRequest(string ProviderType, string ApiKey);

public record UpdatePriorityRequest(List<string> ProviderIds);

public record CreatePromptTemplateRequest(
    string? AppId,
    string Name,
    string Type,
    string Template,
    string? Variables,
    string? Description,
    bool IsDefault
);

public record UpdatePromptTemplateRequest(
    string? Name,
    string? Template,
    string? Variables,
    string? Description,
    bool? IsDefault,
    bool? IsActive
);

#endregion
