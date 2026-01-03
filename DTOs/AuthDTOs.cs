namespace DevApi.DTOs;

// Request DTOs
public record HubLoginRequest(string Email, string Password);
public record AppLoginRequest(string Email, string Password);
public record RegisterRequest(string Email, string Password, string? FirstName, string? LastName);
public record RefreshTokenRequest(string RefreshToken);
public record ForgotPasswordRequest(string Email);
public record ResetPasswordRequest(string Token, string NewPassword);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

// Response DTOs
public record AuthResponse(
    string AccessToken,
    string RefreshToken,
    UserInfo User
);

public record UserInfo(
    string Id,
    string Email,
    string? FirstName,
    string? LastName,
    string Role,
    string? AppId = null
);

public record MeResponse(
    string Id,
    string Email,
    string? FirstName,
    string? LastName,
    string Role,
    string? AppId,
    DateTime? LastLoginAt
);
