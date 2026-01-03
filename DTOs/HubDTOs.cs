namespace DevApi.DTOs;

public record DashboardStats(
    int TotalApps,
    int ActiveApps,
    int TotalUsers,
    int TotalApiKeys,
    int TotalCampaigns,
    int TotalLeads,
    int TotalEmailsSent,
    List<RecentActivity> RecentActivity
);

public record RecentActivity(
    string Id,
    string Type,
    string Description,
    DateTime Timestamp,
    string? EntityId,
    string? EntityType
);

public record AppSummary(
    string Id,
    string Name,
    string Slug,
    string? Description,
    string Status,
    int UserCount,
    int CampaignCount,
    DateTime CreatedAt
);

public record CreateAppRequest(
    string Name,
    string Slug,
    string? Description
);

public record UpdateAppRequest(
    string? Name,
    string? Description,
    string? Status
);

public record AppUserSummary(
    string Id,
    string Email,
    string? FirstName,
    string? LastName,
    string Role,
    string Status,
    DateTime? LastLoginAt,
    DateTime CreatedAt
);

public record CreateUserRequest(
    string Email,
    string Password,
    string? FirstName,
    string? LastName,
    string Role
);

public record UpdateUserRequest(
    string? FirstName,
    string? LastName,
    string? Role,
    string? Status
);

public record AuditLogEntry(
    string Id,
    string Action,
    string? EntityType,
    string? EntityId,
    string? Details,
    string? UserId,
    string? IpAddress,
    DateTime Timestamp
);
