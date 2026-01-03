namespace DevApi.DTOs;

#region Campaign DTOs

public record CampaignSummary(
    string Id,
    string Name,
    string? Description,
    string Status,
    string Type,
    int TotalLeads,
    int ContactedLeads,
    int ConvertedLeads,
    int RepliedLeads,
    DateTime CreatedAt,
    DateTime? StartedAt
);

public record CreateCampaignRequest(
    string Name,
    string? Description,
    string Type
);

public record UpdateCampaignRequest(
    string? Name,
    string? Description,
    string? Status,
    string? Type
);

#endregion

#region Lead DTOs

public record LeadSummary(
    string Id,
    string CampaignId,
    string? PersonaId,
    string? FirstName,
    string? LastName,
    string Email,
    string? Phone,
    string? Company,
    string? Title,
    string? Location,
    string? LinkedInUrl,
    string Status,
    int Score,
    string Source,
    int EmailsSent,
    int EmailsOpened,
    int Replies,
    DateTime? LastContactedAt,
    DateTime? LastRepliedAt,
    string? Notes,
    string? Tags,
    DateTime CreatedAt,
    PersonaSummary? Persona
);

public record CreateLeadRequest(
    string CampaignId,
    string? PersonaId,
    string? FirstName,
    string? LastName,
    string Email,
    string? Phone,
    string? Company,
    string? Title,
    string? Location,
    string? LinkedInUrl,
    string? Source,
    string? Notes,
    string? Tags
);

public record UpdateLeadRequest(
    string? PersonaId,
    string? FirstName,
    string? LastName,
    string? Email,
    string? Phone,
    string? Company,
    string? Title,
    string? Location,
    string? LinkedInUrl,
    string? Status,
    int? Score,
    string? Notes,
    string? Tags
);

public record BulkLeadImportRequest(
    string CampaignId,
    List<CreateLeadRequest> Leads
);

#endregion

#region Email Account DTOs

public record EmailAccountSummary(
    string Id,
    string Email,
    string Name,
    string Provider,
    string Status,
    bool IsVerified,
    int DailyLimit,
    int? WarmupDaysCompleted,
    int TotalSent,
    int TotalDelivered,
    int TotalOpened,
    int TotalClicked,
    int TotalReplied,
    int TotalBounced,
    DateTime CreatedAt
);

public record CreateEmailAccountRequest(
    string Email,
    string Name,
    string Provider,
    string? SmtpHost,
    int? SmtpPort,
    string? SmtpUsername,
    string? SmtpPassword,
    string? ImapHost,
    int? ImapPort,
    string? ImapUsername,
    string? ImapPassword,
    string? ApiKey,
    int DailyLimit
);

public record UpdateEmailAccountRequest(
    string? Name,
    string? Status,
    int? DailyLimit,
    string? SmtpHost,
    int? SmtpPort,
    string? SmtpUsername,
    string? SmtpPassword,
    string? ImapHost,
    int? ImapPort,
    string? ImapUsername,
    string? ImapPassword,
    string? ApiKey
);

#endregion

#region Dashboard Stats

public record AgentDashboardStats(
    int TotalCampaigns,
    int ActiveCampaigns,
    int TotalLeads,
    int QualifiedLeads,
    int ConvertedLeads,
    int TotalEmailsSent,
    int TotalReplies,
    double ReplyRate,
    double ConversionRate,
    List<CampaignPerformance> TopCampaigns,
    List<LeadStatusCount> LeadsByStatus
);

public record CampaignPerformance(
    string Id,
    string Name,
    int TotalLeads,
    int Converted,
    double ConversionRate
);

public record LeadStatusCount(
    string Status,
    int Count
);

#endregion
