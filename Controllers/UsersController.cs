using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using DevApi.Data;
using DevApi.DTOs;
using DevApi.Models;
using DevApi.Services;
using DevApi.Validators;

namespace DevApi.Controllers;

[ApiController]
[Route("api/users")]
[Authorize]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IAuthService _authService;

    public UsersController(AppDbContext db, IAuthService authService)
    {
        _db = db;
        _authService = authService;
    }

    private string? GetUserId() => User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    private string? GetRole() => User.FindFirst(ClaimTypes.Role)?.Value;
    private string? GetAppId() => User.FindFirst("appId")?.Value;

    /// <summary>
    /// Get current user profile
    /// </summary>
    [HttpGet("me")]
    public async Task<IActionResult> GetProfile()
    {
        var userId = GetUserId();
        var role = GetRole();

        if (role == "super_admin")
        {
            var admin = await _db.SuperAdmins.FindAsync(userId);
            if (admin == null) return NotFound();

            return Ok(new
            {
                admin.Id,
                admin.Email,
                admin.FirstName,
                admin.LastName,
                Role = "super_admin",
                admin.LastLoginAt,
                admin.CreatedAt
            });
        }
        else
        {
            var user = await _db.AppUsers.FindAsync(userId);
            if (user == null) return NotFound();

            return Ok(new
            {
                user.Id,
                user.Email,
                user.FirstName,
                user.LastName,
                user.Role,
                user.Status,
                user.AppId,
                user.LastLoginAt,
                user.CreatedAt
            });
        }
    }

    /// <summary>
    /// Update current user profile
    /// </summary>
    [HttpPut("me")]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest request)
    {
        var userId = GetUserId();
        var role = GetRole();

        if (role == "super_admin")
        {
            var admin = await _db.SuperAdmins.FindAsync(userId);
            if (admin == null) return NotFound();

            if (request.FirstName != null) admin.FirstName = request.FirstName;
            if (request.LastName != null) admin.LastName = request.LastName;
            if (request.Email != null) admin.Email = request.Email;
            admin.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            return Ok(new { message = "Profile updated" });
        }
        else
        {
            var user = await _db.AppUsers.FindAsync(userId);
            if (user == null) return NotFound();

            if (request.FirstName != null) user.FirstName = request.FirstName;
            if (request.LastName != null) user.LastName = request.LastName;
            if (request.Email != null) user.Email = request.Email;
            user.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            return Ok(new { message = "Profile updated" });
        }
    }

    /// <summary>
    /// Change password
    /// </summary>
    [HttpPost("me/change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        var userId = GetUserId();
        var role = GetRole();

        if (role == "super_admin")
        {
            var admin = await _db.SuperAdmins.FindAsync(userId);
            if (admin == null) return NotFound();

            if (!_authService.VerifyPassword(request.CurrentPassword, admin.PasswordHash))
                return BadRequest(new { error = "Current password is incorrect" });

            admin.PasswordHash = _authService.HashPassword(request.NewPassword);
            admin.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            return Ok(new { message = "Password changed successfully" });
        }
        else
        {
            var user = await _db.AppUsers.FindAsync(userId);
            if (user == null) return NotFound();

            if (!_authService.VerifyPassword(request.CurrentPassword, user.PasswordHash))
                return BadRequest(new { error = "Current password is incorrect" });

            user.PasswordHash = _authService.HashPassword(request.NewPassword);
            user.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            return Ok(new { message = "Password changed successfully" });
        }
    }

    /// <summary>
    /// List all super admins (super_admin only)
    /// </summary>
    [HttpGet("admins")]
    [Authorize(Roles = "super_admin")]
    public async Task<IActionResult> GetAdmins()
    {
        var admins = await _db.SuperAdmins
            .Select(a => new
            {
                a.Id,
                a.Email,
                a.FirstName,
                a.LastName,
                Role = "super_admin",
                a.LastLoginAt,
                a.CreatedAt
            })
            .ToListAsync();

        return Ok(admins);
    }

    /// <summary>
    /// Create a new super admin (super_admin only)
    /// </summary>
    [HttpPost("admins")]
    [Authorize(Roles = "super_admin")]
    public async Task<IActionResult> CreateAdmin([FromBody] CreateAdminRequest request)
    {
        var existing = await _db.SuperAdmins.AnyAsync(a => a.Email == request.Email);
        if (existing)
            return BadRequest(new { error = "Email already exists" });

        var admin = new SuperAdmin
        {
            Email = request.Email,
            PasswordHash = _authService.HashPassword(request.Password),
            FirstName = request.FirstName,
            LastName = request.LastName
        };

        _db.SuperAdmins.Add(admin);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetAdmins), new
        {
            admin.Id,
            admin.Email,
            admin.FirstName,
            admin.LastName,
            Role = "super_admin",
            admin.CreatedAt
        });
    }

    /// <summary>
    /// Delete a super admin (super_admin only, cannot delete self)
    /// </summary>
    [HttpDelete("admins/{id}")]
    [Authorize(Roles = "super_admin")]
    public async Task<IActionResult> DeleteAdmin(string id)
    {
        var currentUserId = GetUserId();
        if (id == currentUserId)
            return BadRequest(new { error = "Cannot delete yourself" });

        var admin = await _db.SuperAdmins.FindAsync(id);
        if (admin == null) return NotFound();

        _db.SuperAdmins.Remove(admin);
        await _db.SaveChangesAsync();

        return NoContent();
    }

    /// <summary>
    /// Reset admin password (super_admin only)
    /// </summary>
    [HttpPost("admins/{id}/reset-password")]
    [Authorize(Roles = "super_admin")]
    public async Task<IActionResult> ResetAdminPassword(string id, [FromBody] AdminResetPasswordRequest request)
    {
        var admin = await _db.SuperAdmins.FindAsync(id);
        if (admin == null) return NotFound();

        admin.PasswordHash = _authService.HashPassword(request.NewPassword);
        admin.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return Ok(new { message = "Password reset successfully" });
    }
}

// Request DTOs moved to DevApi.Validators.UserValidators
