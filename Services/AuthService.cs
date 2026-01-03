using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.Models;

namespace DevApi.Services;

public class AuthService : IAuthService
{
    private readonly AppDbContext _db;

    public AuthService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<SuperAdmin?> ValidateHubLogin(string email, string password)
    {
        var admin = await _db.SuperAdmins.FirstOrDefaultAsync(a => a.Email == email);
        if (admin == null) return null;
        if (!VerifyPassword(password, admin.PasswordHash)) return null;

        admin.LastLoginAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return admin;
    }

    public async Task<AppUser?> ValidateAppLogin(string appSlug, string email, string password)
    {
        var app = await _db.Apps.AsNoTracking().FirstOrDefaultAsync(a => a.Slug == appSlug);
        if (app == null || app.Status != "active") return null;

        var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.AppId == app.Id && u.Email == email);
        if (user == null) return null;
        if (!VerifyPassword(password, user.PasswordHash)) return null;
        if (user.Status != "active") return null;

        user.LastLoginAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return user;
    }

    public async Task<AppUser?> RegisterAppUser(string appSlug, string email, string password, string? firstName, string? lastName)
    {
        var app = await _db.Apps.AsNoTracking().FirstOrDefaultAsync(a => a.Slug == appSlug);
        if (app == null || app.Status != "active") return null;

        var existingUser = await _db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.AppId == app.Id && u.Email == email);
        if (existingUser != null) return null;

        var user = new AppUser
        {
            AppId = app.Id,
            Email = email,
            PasswordHash = HashPassword(password),
            FirstName = firstName,
            LastName = lastName,
            Role = "user",
            Status = "active"
        };

        _db.AppUsers.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }

    public string HashPassword(string password)
    {
        return BCrypt.Net.BCrypt.HashPassword(password, 12);
    }

    public bool VerifyPassword(string password, string hash)
    {
        return BCrypt.Net.BCrypt.Verify(password, hash);
    }
}
