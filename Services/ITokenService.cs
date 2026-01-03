using DevApi.Models;

namespace DevApi.Services;

public interface ITokenService
{
    string GenerateAccessToken(string userId, string email, string role, string? appId = null);
    string GenerateRefreshToken();
    (string userId, string email, string role, string? appId) ValidateToken(string token);

    /// <summary>
    /// Blacklist a token (e.g., on logout) to prevent reuse
    /// </summary>
    Task BlacklistTokenAsync(string token, string? userId = null, string reason = "logout");

    /// <summary>
    /// Check if a token has been blacklisted
    /// </summary>
    Task<bool> IsTokenBlacklistedAsync(string token);

    /// <summary>
    /// Hash a token for storage (we never store actual tokens)
    /// </summary>
    string HashToken(string token);

    /// <summary>
    /// Store refresh token for a user
    /// </summary>
    Task StoreRefreshTokenAsync(string userId, string userType, string refreshToken, TimeSpan expiry);

    /// <summary>
    /// Validate a refresh token against stored value
    /// </summary>
    Task<bool> ValidateRefreshTokenAsync(string userId, string userType, string refreshToken);

    /// <summary>
    /// Revoke all refresh tokens for a user (e.g., on password change)
    /// </summary>
    Task RevokeRefreshTokenAsync(string userId, string userType);

    /// <summary>
    /// Clean up expired blacklisted tokens
    /// </summary>
    Task CleanupExpiredTokensAsync();
}
