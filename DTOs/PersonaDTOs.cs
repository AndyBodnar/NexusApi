namespace DevApi.DTOs;

#region Team DTOs

public record TeamSummary(
    string Id,
    string Name,
    string? Description,
    int MaxCapacity,
    int MemberCount,
    DateTime CreatedAt
);

public record CreateTeamRequest(
    string Name,
    string? Description,
    int MaxCapacity
);

public record UpdateTeamRequest(
    string? Name,
    string? Description,
    int? MaxCapacity
);

#endregion

#region Persona DTOs

public record PersonaSummary(
    string Id,
    string? TeamId,
    string Name,
    string? FirstName,
    string? LastName,
    string? Email,
    string? Title,
    string Role,
    string Tone,
    int TotalInteractions,
    int SuccessfulInteractions,
    DateTime CreatedAt
);

public record PersonaDetail(
    string Id,
    string? TeamId,
    string Name,
    string? FirstName,
    string? LastName,
    string? Email,
    string? Phone,
    string? Title,
    string? Department,
    string Role,
    string Tone,
    string? Bio,
    string? Avatar,
    string? Timezone,
    string? WorkingHours,
    bool IsActive,
    int TotalInteractions,
    int SuccessfulInteractions,
    DateTime CreatedAt,
    TeamSummary? Team
);

public record CreatePersonaRequest(
    string? TeamId,
    string Name,
    string? FirstName,
    string? LastName,
    string? Email,
    string? Phone,
    string? Title,
    string? Department,
    string Role,
    string Tone,
    string? Bio,
    string? Avatar,
    string? Timezone,
    string? WorkingHours
);

public record UpdatePersonaRequest(
    string? TeamId,
    string? Name,
    string? FirstName,
    string? LastName,
    string? Email,
    string? Phone,
    string? Title,
    string? Department,
    string? Role,
    string? Tone,
    string? Bio,
    string? Avatar,
    string? Timezone,
    string? WorkingHours,
    bool? IsActive
);

#endregion
