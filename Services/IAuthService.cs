using DevApi.Models;

namespace DevApi.Services;

public interface IAuthService
{
    Task<SuperAdmin?> ValidateHubLogin(string email, string password);
    Task<AppUser?> ValidateAppLogin(string appSlug, string email, string password);
    Task<AppUser?> RegisterAppUser(string appSlug, string email, string password, string? firstName, string? lastName);
    string HashPassword(string password);
    bool VerifyPassword(string password, string hash);
}
