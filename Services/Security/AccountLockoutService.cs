using Microsoft.Extensions.Caching.Memory;

namespace DevApi.Services.Security;

/// <summary>
/// Service for tracking and enforcing account lockout after failed login attempts.
/// Uses in-memory cache for high-performance lockout checking.
/// </summary>
public interface IAccountLockoutService
{
    /// <summary>Records a failed login attempt for an account</summary>
    void RecordFailedAttempt(string identifier, string? ipAddress = null);

    /// <summary>Clears failed attempts after successful login</summary>
    void ClearFailedAttempts(string identifier);

    /// <summary>Checks if an account is currently locked out</summary>
    bool IsLockedOut(string identifier);

    /// <summary>Gets remaining lockout time, if any</summary>
    TimeSpan? GetRemainingLockoutTime(string identifier);

    /// <summary>Gets the number of failed attempts</summary>
    int GetFailedAttemptCount(string identifier);
}

public class AccountLockoutService : IAccountLockoutService
{
    private readonly IMemoryCache _cache;
    private readonly ILogger<AccountLockoutService> _logger;

    // Lockout configuration
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan AttemptTrackingWindow = TimeSpan.FromMinutes(30);

    // Cache key prefixes
    private const string FailedAttemptsPrefix = "lockout:attempts:";
    private const string LockoutPrefix = "lockout:locked:";

    public AccountLockoutService(IMemoryCache cache, ILogger<AccountLockoutService> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    public void RecordFailedAttempt(string identifier, string? ipAddress = null)
    {
        if (string.IsNullOrEmpty(identifier)) return;

        var key = GetAttemptsKey(identifier);
        var attempts = _cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = AttemptTrackingWindow;
            return new FailedAttemptInfo();
        })!;

        attempts.Count++;
        attempts.LastAttemptAt = DateTime.UtcNow;
        attempts.IpAddresses.Add(ipAddress ?? "unknown");

        _cache.Set(key, attempts, AttemptTrackingWindow);

        _logger.LogWarning(
            "Failed login attempt {Count}/{Max} for {Identifier} from {IP}",
            attempts.Count, MaxFailedAttempts, identifier, ipAddress ?? "unknown");

        // Check if we need to lock out
        if (attempts.Count >= MaxFailedAttempts)
        {
            LockAccount(identifier);
        }
    }

    public void ClearFailedAttempts(string identifier)
    {
        if (string.IsNullOrEmpty(identifier)) return;

        _cache.Remove(GetAttemptsKey(identifier));
        _cache.Remove(GetLockoutKey(identifier));
    }

    public bool IsLockedOut(string identifier)
    {
        if (string.IsNullOrEmpty(identifier)) return false;

        var lockoutKey = GetLockoutKey(identifier);
        return _cache.TryGetValue(lockoutKey, out DateTime lockoutEnd) && lockoutEnd > DateTime.UtcNow;
    }

    public TimeSpan? GetRemainingLockoutTime(string identifier)
    {
        if (string.IsNullOrEmpty(identifier)) return null;

        var lockoutKey = GetLockoutKey(identifier);
        if (_cache.TryGetValue(lockoutKey, out DateTime lockoutEnd))
        {
            var remaining = lockoutEnd - DateTime.UtcNow;
            return remaining > TimeSpan.Zero ? remaining : null;
        }

        return null;
    }

    public int GetFailedAttemptCount(string identifier)
    {
        if (string.IsNullOrEmpty(identifier)) return 0;

        var key = GetAttemptsKey(identifier);
        if (_cache.TryGetValue(key, out FailedAttemptInfo? attempts))
        {
            return attempts?.Count ?? 0;
        }

        return 0;
    }

    private void LockAccount(string identifier)
    {
        var lockoutEnd = DateTime.UtcNow.Add(LockoutDuration);
        _cache.Set(GetLockoutKey(identifier), lockoutEnd, LockoutDuration);

        _logger.LogWarning(
            "Account {Identifier} locked out until {LockoutEnd} due to {Count} failed attempts",
            identifier, lockoutEnd, MaxFailedAttempts);
    }

    private static string GetAttemptsKey(string identifier) => $"{FailedAttemptsPrefix}{identifier.ToLowerInvariant()}";
    private static string GetLockoutKey(string identifier) => $"{LockoutPrefix}{identifier.ToLowerInvariant()}";

    private class FailedAttemptInfo
    {
        public int Count { get; set; }
        public DateTime LastAttemptAt { get; set; }
        public HashSet<string> IpAddresses { get; } = new();
    }
}
