using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using DevApi.Data;
using DevApi.Models;

namespace DevApi.Services;

public class TokenService : ITokenService
{
    private readonly IConfiguration _config;
    private readonly AppDbContext _db;
    private readonly string _jwtKey;
    private readonly string _jwtIssuer;
    private readonly string _jwtAudience;
    private readonly int _expirationMinutes;

    public TokenService(IConfiguration config, AppDbContext db)
    {
        _config = config;
        _db = db;

        // Get JWT key - must be configured (no fallback for security)
        _jwtKey = _config["Jwt:Key"]
            ?? throw new InvalidOperationException("Jwt:Key must be configured");

        if (_jwtKey.Length < 32)
            throw new InvalidOperationException("Jwt:Key must be at least 32 characters");

        _jwtIssuer = _config["Jwt:Issuer"] ?? "DevApi";
        _jwtAudience = _config["Jwt:Audience"] ?? "DevDashboard";
        _expirationMinutes = int.TryParse(_config["Jwt:ExpirationMinutes"], out var exp) ? exp : 30;
    }

    public string GenerateAccessToken(string userId, string email, string role, string? appId = null)
    {
        var securityKey = new SymmetricSecurityKey(Encoding.ASCII.GetBytes(_jwtKey));
        var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Role, role)
        };

        if (appId != null)
        {
            claims.Add(new Claim("appId", appId));
        }

        var token = new JwtSecurityToken(
            issuer: _jwtIssuer,
            audience: _jwtAudience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(_expirationMinutes),
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public string GenerateRefreshToken()
    {
        var randomBytes = new byte[64];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomBytes);
        return Convert.ToBase64String(randomBytes);
    }

    public (string userId, string email, string role, string? appId) ValidateToken(string token)
    {
        var tokenHandler = new JwtSecurityTokenHandler();
        var securityKey = new SymmetricSecurityKey(Encoding.ASCII.GetBytes(_jwtKey));

        var principal = tokenHandler.ValidateToken(token, new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = securityKey,
            ValidateIssuer = true,
            ValidIssuer = _jwtIssuer,
            ValidateAudience = true,
            ValidAudience = _jwtAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        }, out _);

        var userId = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "";
        var email = principal.FindFirst(ClaimTypes.Email)?.Value ?? "";
        var role = principal.FindFirst(ClaimTypes.Role)?.Value ?? "";
        var appId = principal.FindFirst("appId")?.Value;

        return (userId, email, role, appId);
    }

    public string HashToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public async Task BlacklistTokenAsync(string token, string? userId = null, string reason = "logout")
    {
        // Try to extract expiration from JWT
        DateTime expiresAt;
        try
        {
            var handler = new JwtSecurityTokenHandler();
            var jwt = handler.ReadJwtToken(token);
            expiresAt = jwt.ValidTo;
        }
        catch
        {
            // If we can't read the token, blacklist for default duration
            expiresAt = DateTime.UtcNow.AddMinutes(_expirationMinutes);
        }

        var blacklistEntry = new TokenBlacklist
        {
            TokenHash = HashToken(token),
            ExpiresAt = expiresAt,
            UserId = userId,
            Reason = reason
        };

        _db.TokenBlacklist.Add(blacklistEntry);
        await _db.SaveChangesAsync();
    }

    public async Task<bool> IsTokenBlacklistedAsync(string token)
    {
        var tokenHash = HashToken(token);
        return await _db.TokenBlacklist
            .AnyAsync(t => t.TokenHash == tokenHash && t.ExpiresAt > DateTime.UtcNow);
    }

    public async Task StoreRefreshTokenAsync(string userId, string userType, string refreshToken, TimeSpan expiry)
    {
        var tokenHash = HashToken(refreshToken);
        var expiresAt = DateTime.UtcNow.Add(expiry);

        if (userType == "super_admin")
        {
            var admin = await _db.SuperAdmins.FindAsync(userId);
            if (admin != null)
            {
                admin.RefreshToken = tokenHash;
                admin.RefreshTokenExpiry = expiresAt;
                await _db.SaveChangesAsync();
            }
        }
        else
        {
            var user = await _db.AppUsers.FindAsync(userId);
            if (user != null)
            {
                user.RefreshToken = tokenHash;
                user.RefreshTokenExpiry = expiresAt;
                await _db.SaveChangesAsync();
            }
        }
    }

    public async Task<bool> ValidateRefreshTokenAsync(string userId, string userType, string refreshToken)
    {
        var tokenHash = HashToken(refreshToken);

        if (userType == "super_admin")
        {
            var admin = await _db.SuperAdmins.FindAsync(userId);
            if (admin == null) return false;

            return admin.RefreshToken == tokenHash &&
                   admin.RefreshTokenExpiry.HasValue &&
                   admin.RefreshTokenExpiry.Value > DateTime.UtcNow;
        }
        else
        {
            var user = await _db.AppUsers.FindAsync(userId);
            if (user == null) return false;

            return user.RefreshToken == tokenHash &&
                   user.RefreshTokenExpiry.HasValue &&
                   user.RefreshTokenExpiry.Value > DateTime.UtcNow;
        }
    }

    public async Task RevokeRefreshTokenAsync(string userId, string userType)
    {
        if (userType == "super_admin")
        {
            var admin = await _db.SuperAdmins.FindAsync(userId);
            if (admin != null)
            {
                admin.RefreshToken = null;
                admin.RefreshTokenExpiry = null;
                await _db.SaveChangesAsync();
            }
        }
        else
        {
            var user = await _db.AppUsers.FindAsync(userId);
            if (user != null)
            {
                user.RefreshToken = null;
                user.RefreshTokenExpiry = null;
                await _db.SaveChangesAsync();
            }
        }
    }

    public async Task CleanupExpiredTokensAsync()
    {
        // Delete blacklisted tokens that have already expired
        var cutoff = DateTime.UtcNow;
        var expiredTokens = await _db.TokenBlacklist
            .Where(t => t.ExpiresAt < cutoff)
            .ToListAsync();

        if (expiredTokens.Count > 0)
        {
            _db.TokenBlacklist.RemoveRange(expiredTokens);
            await _db.SaveChangesAsync();
        }
    }
}
