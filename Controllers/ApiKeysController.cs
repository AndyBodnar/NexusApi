using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using DevApi.Data;
using DevApi.Models;

namespace DevApi.Controllers;

[ApiController]
[Route("api/api-keys")]
[Authorize]
public class ApiKeysController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<ApiKeysController> _logger;

    public ApiKeysController(AppDbContext db, ILogger<ApiKeysController> logger)
    {
        _db = db;
        _logger = logger;
    }

    private string? GetAppId() => User.FindFirst("appId")?.Value;
    private string? GetRole() => User.FindFirst(ClaimTypes.Role)?.Value;

    /// <summary>
    /// Verifies that the API key belongs to the current user's app
    /// </summary>
    private async Task<ApiKey?> GetApiKeyWithOwnershipCheck(string keyId)
    {
        var apiKey = await _db.ApiKeys.FindAsync(keyId);
        if (apiKey == null) return null;

        var appId = GetAppId();
        // Super admins (no appId) can access any key
        if (appId != null && apiKey.AppId != appId) return null;

        return apiKey;
    }

    /// <summary>
    /// List all API keys for the current app
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetApiKeys([FromQuery] bool? isActive = null)
    {
        var appId = GetAppId();
        var query = _db.ApiKeys.AsNoTracking().AsQueryable();

        if (appId != null)
            query = query.Where(k => k.AppId == appId);

        if (isActive.HasValue)
            query = query.Where(k => k.IsActive == isActive.Value);

        var keys = await query
            .OrderByDescending(k => k.CreatedAt)
            .Select(k => new ApiKeySummary(
                k.Id,
                k.Name,
                k.KeyPrefix,
                k.IsActive,
                k.CreatedAt,
                k.LastUsedAt,
                k.ExpiresAt
            ))
            .ToListAsync();

        return Ok(keys);
    }

    /// <summary>
    /// Get a single API key by ID
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetApiKey(string id)
    {
        var apiKey = await GetApiKeyWithOwnershipCheck(id);
        if (apiKey == null) return NotFound(new { error = "API key not found" });

        return Ok(new ApiKeySummary(
            apiKey.Id,
            apiKey.Name,
            apiKey.KeyPrefix,
            apiKey.IsActive,
            apiKey.CreatedAt,
            apiKey.LastUsedAt,
            apiKey.ExpiresAt
        ));
    }

    /// <summary>
    /// Create a new API key
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CreateApiKey([FromBody] CreateApiKeyRequest request)
    {
        var appId = GetAppId();
        if (appId == null)
            return BadRequest(new { error = "App context required" });

        if (string.IsNullOrEmpty(request.Name))
            return BadRequest(new { error = "Name is required" });

        // Generate secure random key
        var keyBytes = new byte[32];
        using (var rng = RandomNumberGenerator.Create())
        {
            rng.GetBytes(keyBytes);
        }
        var rawKey = Convert.ToBase64String(keyBytes).Replace("+", "-").Replace("/", "_").TrimEnd('=');
        var keyPrefix = rawKey[..8];

        // Hash the key for storage
        using var sha256 = SHA256.Create();
        var keyHash = Convert.ToBase64String(sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(rawKey)));

        var apiKey = new ApiKey
        {
            AppId = appId,
            Name = request.Name,
            KeyHash = keyHash,
            KeyPrefix = keyPrefix,
            IsActive = true,
            ExpiresAt = request.ExpiresAt
        };

        _db.ApiKeys.Add(apiKey);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Created API key {KeyId} for app {AppId}", apiKey.Id, appId);

        // Return the raw key only once - it cannot be retrieved again
        return CreatedAtAction(nameof(GetApiKey), new { id = apiKey.Id }, new
        {
            id = apiKey.Id,
            name = apiKey.Name,
            key = rawKey, // Only returned on creation
            keyPrefix = keyPrefix,
            isActive = apiKey.IsActive,
            createdAt = apiKey.CreatedAt,
            expiresAt = apiKey.ExpiresAt,
            message = "Save this key securely. It cannot be retrieved again."
        });
    }

    /// <summary>
    /// Update an API key (name, status, expiration)
    /// </summary>
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateApiKey(string id, [FromBody] UpdateApiKeyRequest request)
    {
        var apiKey = await GetApiKeyWithOwnershipCheck(id);
        if (apiKey == null) return NotFound(new { error = "API key not found" });

        if (request.Name != null) apiKey.Name = request.Name;
        if (request.IsActive.HasValue) apiKey.IsActive = request.IsActive.Value;
        if (request.ExpiresAt.HasValue) apiKey.ExpiresAt = request.ExpiresAt;

        await _db.SaveChangesAsync();

        _logger.LogInformation("Updated API key {KeyId}", id);

        return Ok(new ApiKeySummary(
            apiKey.Id,
            apiKey.Name,
            apiKey.KeyPrefix,
            apiKey.IsActive,
            apiKey.CreatedAt,
            apiKey.LastUsedAt,
            apiKey.ExpiresAt
        ));
    }

    /// <summary>
    /// Revoke (deactivate) an API key
    /// </summary>
    [HttpPost("{id}/revoke")]
    public async Task<IActionResult> RevokeApiKey(string id)
    {
        var apiKey = await GetApiKeyWithOwnershipCheck(id);
        if (apiKey == null) return NotFound(new { error = "API key not found" });

        apiKey.IsActive = false;
        await _db.SaveChangesAsync();

        _logger.LogInformation("Revoked API key {KeyId}", id);

        return Ok(new { message = "API key revoked successfully" });
    }

    /// <summary>
    /// Delete an API key permanently
    /// </summary>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteApiKey(string id)
    {
        var apiKey = await GetApiKeyWithOwnershipCheck(id);
        if (apiKey == null) return NotFound(new { error = "API key not found" });

        _db.ApiKeys.Remove(apiKey);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Deleted API key {KeyId}", id);

        return NoContent();
    }

    /// <summary>
    /// Regenerate an API key (creates new key, invalidates old one)
    /// </summary>
    [HttpPost("{id}/regenerate")]
    public async Task<IActionResult> RegenerateApiKey(string id)
    {
        var apiKey = await GetApiKeyWithOwnershipCheck(id);
        if (apiKey == null) return NotFound(new { error = "API key not found" });

        // Generate new secure random key
        var keyBytes = new byte[32];
        using (var rng = RandomNumberGenerator.Create())
        {
            rng.GetBytes(keyBytes);
        }
        var rawKey = Convert.ToBase64String(keyBytes).Replace("+", "-").Replace("/", "_").TrimEnd('=');
        var keyPrefix = rawKey[..8];

        // Hash the key for storage
        using var sha256 = SHA256.Create();
        var keyHash = Convert.ToBase64String(sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(rawKey)));

        apiKey.KeyHash = keyHash;
        apiKey.KeyPrefix = keyPrefix;
        apiKey.CreatedAt = DateTime.UtcNow;
        apiKey.LastUsedAt = null;

        await _db.SaveChangesAsync();

        _logger.LogInformation("Regenerated API key {KeyId}", id);

        return Ok(new
        {
            id = apiKey.Id,
            name = apiKey.Name,
            key = rawKey,
            keyPrefix = keyPrefix,
            isActive = apiKey.IsActive,
            createdAt = apiKey.CreatedAt,
            expiresAt = apiKey.ExpiresAt,
            message = "Save this key securely. It cannot be retrieved again."
        });
    }
}

// DTOs
public record ApiKeySummary(
    string Id,
    string Name,
    string KeyPrefix,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? LastUsedAt,
    DateTime? ExpiresAt
);

public record CreateApiKeyRequest(
    string Name,
    DateTime? ExpiresAt
);

public record UpdateApiKeyRequest(
    string? Name,
    bool? IsActive,
    DateTime? ExpiresAt
);
