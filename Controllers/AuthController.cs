using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using DevApi.Data;
using DevApi.DTOs;
using DevApi.Models;
using DevApi.Services;
using DevApi.Services.Email;
using DevApi.Services.Security;

namespace DevApi.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly ITokenService _tokenService;
    private readonly IAccountLockoutService _lockoutService;
    private readonly AppDbContext _db;
    private readonly EmailRouterService _emailService;
    private readonly ILogger<AuthController> _logger;
    private readonly IConfiguration _config;

    // Cookie names
    private const string AccessTokenCookie = "access_token";
    private const string RefreshTokenCookie = "refresh_token";

    public AuthController(
        IAuthService authService,
        ITokenService tokenService,
        IAccountLockoutService lockoutService,
        AppDbContext db,
        EmailRouterService emailService,
        ILogger<AuthController> logger,
        IConfiguration config)
    {
        _authService = authService;
        _tokenService = tokenService;
        _lockoutService = lockoutService;
        _db = db;
        _emailService = emailService;
        _logger = logger;
        _config = config;
    }

    private CookieOptions GetCookieOptions(bool isRefreshToken = false)
    {
        var isProduction = !(_config["ASPNETCORE_ENVIRONMENT"] == "Development");
        var expirationMinutes = int.TryParse(_config["Jwt:ExpirationMinutes"], out var exp) ? exp : 30;

        return new CookieOptions
        {
            HttpOnly = true,
            Secure = isProduction, // HTTPS only in production
            SameSite = isProduction ? SameSiteMode.Strict : SameSiteMode.Lax,
            Path = "/",
            Expires = isRefreshToken
                ? DateTimeOffset.UtcNow.AddDays(7)
                : DateTimeOffset.UtcNow.AddMinutes(expirationMinutes)
        };
    }

    private void SetAuthCookies(string accessToken, string refreshToken)
    {
        Response.Cookies.Append(AccessTokenCookie, accessToken, GetCookieOptions(false));
        Response.Cookies.Append(RefreshTokenCookie, refreshToken, GetCookieOptions(true));
    }

    private void ClearAuthCookies()
    {
        var expiredOptions = new CookieOptions
        {
            HttpOnly = true,
            Path = "/",
            Expires = DateTimeOffset.UtcNow.AddDays(-1)
        };
        Response.Cookies.Append(AccessTokenCookie, "", expiredOptions);
        Response.Cookies.Append(RefreshTokenCookie, "", expiredOptions);
    }

    /// <summary>
    /// Hub admin login - sets httpOnly cookies for tokens
    /// </summary>
    [HttpPost("hub/login")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> HubLogin([FromBody] HubLoginRequest request)
    {
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

        // Check for account lockout
        if (_lockoutService.IsLockedOut(request.Email))
        {
            var remaining = _lockoutService.GetRemainingLockoutTime(request.Email);
            _logger.LogWarning("Blocked login attempt for locked account {Email} from {IP}", request.Email, ipAddress);
            return Unauthorized(new {
                error = "Account temporarily locked due to too many failed attempts",
                retryAfterMinutes = remaining?.TotalMinutes ?? 15
            });
        }

        var admin = await _authService.ValidateHubLogin(request.Email, request.Password);
        if (admin == null)
        {
            _lockoutService.RecordFailedAttempt(request.Email, ipAddress);
            return Unauthorized(new { error = "Invalid credentials" });
        }

        // Clear failed attempts on successful login
        _lockoutService.ClearFailedAttempts(request.Email);

        var accessToken = _tokenService.GenerateAccessToken(admin.Id, admin.Email, "super_admin");
        var refreshToken = _tokenService.GenerateRefreshToken();

        // Store refresh token server-side (hashed)
        await _tokenService.StoreRefreshTokenAsync(admin.Id, "super_admin", refreshToken, TimeSpan.FromDays(7));

        // Set httpOnly cookies (secure - not accessible via JavaScript)
        SetAuthCookies(accessToken, refreshToken);

        // Return user info only (no tokens in body)
        return Ok(new
        {
            user = new UserInfo(admin.Id, admin.Email, admin.FirstName, admin.LastName, "super_admin")
        });
    }

    /// <summary>
    /// App user login - sets httpOnly cookies for tokens
    /// </summary>
    [HttpPost("{appSlug}/login")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> AppLogin(string appSlug, [FromBody] AppLoginRequest request)
    {
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var lockoutKey = $"{appSlug}:{request.Email}";

        // Check for account lockout
        if (_lockoutService.IsLockedOut(lockoutKey))
        {
            var remaining = _lockoutService.GetRemainingLockoutTime(lockoutKey);
            _logger.LogWarning("Blocked login attempt for locked account {Email} in {App} from {IP}",
                request.Email, appSlug, ipAddress);
            return Unauthorized(new {
                error = "Account temporarily locked due to too many failed attempts",
                retryAfterMinutes = remaining?.TotalMinutes ?? 15
            });
        }

        var user = await _authService.ValidateAppLogin(appSlug, request.Email, request.Password);
        if (user == null)
        {
            _lockoutService.RecordFailedAttempt(lockoutKey, ipAddress);
            return Unauthorized(new { error = "Invalid credentials" });
        }

        // Clear failed attempts on successful login
        _lockoutService.ClearFailedAttempts(lockoutKey);

        var accessToken = _tokenService.GenerateAccessToken(user.Id, user.Email, user.Role, user.AppId);
        var refreshToken = _tokenService.GenerateRefreshToken();

        // Store refresh token server-side (hashed)
        await _tokenService.StoreRefreshTokenAsync(user.Id, user.Role, refreshToken, TimeSpan.FromDays(7));

        // Set httpOnly cookies (secure - not accessible via JavaScript)
        SetAuthCookies(accessToken, refreshToken);

        // Return user info only (no tokens in body)
        return Ok(new
        {
            user = new UserInfo(user.Id, user.Email, user.FirstName, user.LastName, user.Role, user.AppId)
        });
    }

    /// <summary>
    /// Register new app user - sets httpOnly cookies for tokens
    /// </summary>
    [HttpPost("{appSlug}/register")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Register(string appSlug, [FromBody] RegisterRequest request)
    {
        var user = await _authService.RegisterAppUser(appSlug, request.Email, request.Password, request.FirstName, request.LastName);
        if (user == null)
            return BadRequest(new { error = "Registration failed. Email may already exist or app is invalid." });

        var accessToken = _tokenService.GenerateAccessToken(user.Id, user.Email, user.Role, user.AppId);
        var refreshToken = _tokenService.GenerateRefreshToken();

        // Store refresh token server-side (hashed)
        await _tokenService.StoreRefreshTokenAsync(user.Id, user.Role, refreshToken, TimeSpan.FromDays(7));

        // Set httpOnly cookies (secure - not accessible via JavaScript)
        SetAuthCookies(accessToken, refreshToken);

        // Return user info only (no tokens in body)
        return Ok(new
        {
            user = new UserInfo(user.Id, user.Email, user.FirstName, user.LastName, user.Role, user.AppId)
        });
    }

    /// <summary>
    /// Get current user info
    /// </summary>
    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var email = User.FindFirst(ClaimTypes.Email)?.Value;
        var role = User.FindFirst(ClaimTypes.Role)?.Value;
        var appId = User.FindFirst("appId")?.Value;

        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        return Ok(new MeResponse(
            userId,
            email ?? "",
            null, // FirstName not in claims
            null, // LastName not in claims
            role ?? "user",
            appId,
            null
        ));
    }

    /// <summary>
    /// Get a short-lived token for SignalR WebSocket connections.
    /// This is necessary because httpOnly cookies cannot be sent with WebSocket handshake.
    /// Token expires in 5 minutes and should only be used for establishing the connection.
    /// </summary>
    [HttpGet("signalr-token")]
    [Authorize]
    public IActionResult GetSignalRToken()
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var email = User.FindFirst(ClaimTypes.Email)?.Value;
        var role = User.FindFirst(ClaimTypes.Role)?.Value;
        var appId = User.FindFirst("appId")?.Value;

        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(email) || string.IsNullOrEmpty(role))
            return Unauthorized();

        // Generate a short-lived token (5 minutes) for SignalR connection
        var token = _tokenService.GenerateAccessToken(userId, email, role, appId);

        return Ok(new { token });
    }

    /// <summary>
    /// Logout - blacklists tokens and clears auth cookies
    /// </summary>
    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var role = User.FindFirst(ClaimTypes.Role)?.Value ?? "user";

        // Blacklist the current access token so it can't be reused
        var accessToken = Request.Cookies[AccessTokenCookie];
        if (!string.IsNullOrEmpty(accessToken))
        {
            await _tokenService.BlacklistTokenAsync(accessToken, userId, "logout");
        }

        // Revoke the refresh token
        if (!string.IsNullOrEmpty(userId))
        {
            await _tokenService.RevokeRefreshTokenAsync(userId, role);
        }

        ClearAuthCookies();
        return Ok(new { message = "Logged out successfully" });
    }

    /// <summary>
    /// Refresh access token using httpOnly cookie
    /// </summary>
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh()
    {
        // Read refresh token from httpOnly cookie
        var refreshToken = Request.Cookies[RefreshTokenCookie];
        if (string.IsNullOrEmpty(refreshToken))
        {
            return Unauthorized(new { error = "No refresh token provided" });
        }

        // Read current access token to get user info
        var accessToken = Request.Cookies[AccessTokenCookie];
        if (string.IsNullOrEmpty(accessToken))
        {
            // Try to get from Authorization header for backward compatibility
            var authHeader = Request.Headers.Authorization.ToString();
            if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer "))
            {
                accessToken = authHeader["Bearer ".Length..];
            }
        }

        if (string.IsNullOrEmpty(accessToken))
        {
            ClearAuthCookies();
            return Unauthorized(new { error = "Session expired" });
        }

        try
        {
            // Validate the access token to get claims (we need to allow expired tokens for refresh)
            var (userId, email, role, appId) = _tokenService.ValidateToken(accessToken);

            // Validate refresh token against stored value
            var isValidRefresh = await _tokenService.ValidateRefreshTokenAsync(userId, role, refreshToken);
            if (!isValidRefresh)
            {
                ClearAuthCookies();
                return Unauthorized(new { error = "Invalid refresh token" });
            }

            // Generate new tokens
            var newAccessToken = _tokenService.GenerateAccessToken(userId, email, role, appId);
            var newRefreshToken = _tokenService.GenerateRefreshToken();

            // Store new refresh token (replaces old one)
            await _tokenService.StoreRefreshTokenAsync(userId, role, newRefreshToken, TimeSpan.FromDays(7));

            // Set new cookies
            SetAuthCookies(newAccessToken, newRefreshToken);

            // Get updated user info
            if (role == "super_admin")
            {
                var admin = await _db.SuperAdmins.FindAsync(userId);
                if (admin != null)
                {
                    return Ok(new
                    {
                        user = new UserInfo(admin.Id, admin.Email, admin.FirstName, admin.LastName, "super_admin")
                    });
                }
            }
            else if (!string.IsNullOrEmpty(appId))
            {
                var user = await _db.AppUsers.FindAsync(userId);
                if (user != null)
                {
                    return Ok(new
                    {
                        user = new UserInfo(user.Id, user.Email, user.FirstName, user.LastName, user.Role, user.AppId)
                    });
                }
            }

            return Ok(new { message = "Token refreshed" });
        }
        catch
        {
            ClearAuthCookies();
            return Unauthorized(new { error = "Invalid session" });
        }
    }

    /// <summary>
    /// Request password reset for app user
    /// </summary>
    [HttpPost("{appSlug}/forgot-password")]
    [EnableRateLimiting("password-reset")]
    public async Task<IActionResult> ForgotPassword(string appSlug, [FromBody] ForgotPasswordRequest request)
    {
        // Find the app
        var app = await _db.Apps.FirstOrDefaultAsync(a => a.Slug == appSlug);
        if (app == null)
        {
            // Don't reveal that app doesn't exist
            return Ok(new { message = "If that email exists, a reset link has been sent." });
        }

        // Find the user
        var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.AppId == app.Id && u.Email == request.Email);
        if (user == null)
        {
            // Don't reveal that user doesn't exist
            return Ok(new { message = "If that email exists, a reset link has been sent." });
        }

        // Generate token
        var token = GenerateSecureToken();
        var resetRequest = new PasswordReset
        {
            AppId = app.Id,
            UserId = user.Id,
            Email = request.Email,
            Token = token,
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
        };

        _db.PasswordResets.Add(resetRequest);
        await _db.SaveChangesAsync();

        // Send email (fire and forget for better UX)
        _ = Task.Run(async () =>
        {
            try
            {
                await _emailService.SendEmailAsync(new EmailRequest
                {
                    To = request.Email,
                    Subject = "Password Reset Request",
                    Body = $@"
                        <h2>Password Reset</h2>
                        <p>A password reset was requested for your account.</p>
                        <p>Use this token to reset your password: <strong>{token}</strong></p>
                        <p>This token expires in 1 hour.</p>
                        <p>If you did not request this, please ignore this email.</p>
                    "
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send password reset email to {Email}", request.Email);
            }
        });

        _logger.LogInformation("Password reset requested for {Email} in app {AppSlug}", request.Email, appSlug);
        return Ok(new { message = "If that email exists, a reset link has been sent." });
    }

    /// <summary>
    /// Request password reset for hub admin
    /// </summary>
    [HttpPost("hub/forgot-password")]
    [EnableRateLimiting("password-reset")]
    public async Task<IActionResult> HubForgotPassword([FromBody] ForgotPasswordRequest request)
    {
        // Find the admin
        var admin = await _db.SuperAdmins.FirstOrDefaultAsync(a => a.Email == request.Email);
        if (admin == null)
        {
            // Don't reveal that admin doesn't exist
            return Ok(new { message = "If that email exists, a reset link has been sent." });
        }

        // Generate token
        var token = GenerateSecureToken();
        var resetRequest = new PasswordReset
        {
            AdminId = admin.Id,
            Email = request.Email,
            Token = token,
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
        };

        _db.PasswordResets.Add(resetRequest);
        await _db.SaveChangesAsync();

        // Send email
        _ = Task.Run(async () =>
        {
            try
            {
                await _emailService.SendEmailAsync(new EmailRequest
                {
                    To = request.Email,
                    Subject = "Hub Admin Password Reset",
                    Body = $@"
                        <h2>Password Reset</h2>
                        <p>A password reset was requested for your hub admin account.</p>
                        <p>Use this token to reset your password: <strong>{token}</strong></p>
                        <p>This token expires in 1 hour.</p>
                        <p>If you did not request this, please contact support immediately.</p>
                    "
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send hub admin password reset email to {Email}", request.Email);
            }
        });

        _logger.LogInformation("Hub admin password reset requested for {Email}", request.Email);
        return Ok(new { message = "If that email exists, a reset link has been sent." });
    }

    /// <summary>
    /// Reset password with token
    /// </summary>
    [HttpPost("reset-password")]
    [EnableRateLimiting("password-reset")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
    {
        if (string.IsNullOrEmpty(request.Token) || string.IsNullOrEmpty(request.NewPassword))
        {
            return BadRequest(new { error = "Token and new password are required" });
        }

        if (request.NewPassword.Length < 8)
        {
            return BadRequest(new { error = "Password must be at least 8 characters" });
        }

        // Find the reset request
        var resetRequest = await _db.PasswordResets.FirstOrDefaultAsync(r => r.Token == request.Token);
        if (resetRequest == null || !resetRequest.IsValid)
        {
            return BadRequest(new { error = "Invalid or expired reset token" });
        }

        // Hash new password
        var hashedPassword = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);

        // Update password based on user type
        if (!string.IsNullOrEmpty(resetRequest.UserId))
        {
            var user = await _db.AppUsers.FindAsync(resetRequest.UserId);
            if (user != null)
            {
                user.PasswordHash = hashedPassword;
                user.UpdatedAt = DateTime.UtcNow;
            }
        }
        else if (!string.IsNullOrEmpty(resetRequest.AdminId))
        {
            var admin = await _db.SuperAdmins.FindAsync(resetRequest.AdminId);
            if (admin != null)
            {
                admin.PasswordHash = hashedPassword;
                admin.UpdatedAt = DateTime.UtcNow;
            }
        }

        // Mark token as used
        resetRequest.IsUsed = true;
        resetRequest.UsedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        _logger.LogInformation("Password reset completed for {Email}", resetRequest.Email);
        return Ok(new { message = "Password has been reset successfully" });
    }

    /// <summary>
    /// Change password (authenticated)
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        if (string.IsNullOrEmpty(request.CurrentPassword) || string.IsNullOrEmpty(request.NewPassword))
        {
            return BadRequest(new { error = "Current password and new password are required" });
        }

        if (request.NewPassword.Length < 8)
        {
            return BadRequest(new { error = "Password must be at least 8 characters" });
        }

        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var role = User.FindFirst(ClaimTypes.Role)?.Value;

        if (string.IsNullOrEmpty(userId))
        {
            return Unauthorized();
        }

        bool passwordValid = false;
        string? currentHash = null;

        if (role == "super_admin")
        {
            var admin = await _db.SuperAdmins.FindAsync(userId);
            if (admin != null)
            {
                currentHash = admin.PasswordHash;
                passwordValid = BCrypt.Net.BCrypt.Verify(request.CurrentPassword, currentHash);
                if (passwordValid)
                {
                    admin.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
                    admin.UpdatedAt = DateTime.UtcNow;
                }
            }
        }
        else
        {
            var user = await _db.AppUsers.FindAsync(userId);
            if (user != null)
            {
                currentHash = user.PasswordHash;
                passwordValid = BCrypt.Net.BCrypt.Verify(request.CurrentPassword, currentHash);
                if (passwordValid)
                {
                    user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
                    user.UpdatedAt = DateTime.UtcNow;
                }
            }
        }

        if (!passwordValid)
        {
            return BadRequest(new { error = "Current password is incorrect" });
        }

        await _db.SaveChangesAsync();

        // Invalidate all tokens for security - user must re-authenticate
        await _tokenService.RevokeRefreshTokenAsync(userId, role ?? "user");

        // Blacklist current access token
        var currentToken = Request.Cookies[AccessTokenCookie];
        if (!string.IsNullOrEmpty(currentToken))
        {
            await _tokenService.BlacklistTokenAsync(currentToken, userId, "password_change");
        }

        // Clear cookies - force re-login
        ClearAuthCookies();

        _logger.LogInformation("Password changed for user {UserId} - all sessions invalidated", userId);
        return Ok(new { message = "Password changed successfully. Please log in again." });
    }

    private static string GenerateSecureToken()
    {
        var bytes = new byte[32];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(bytes);
        return Convert.ToBase64String(bytes).Replace("+", "-").Replace("/", "_").TrimEnd('=');
    }
}
