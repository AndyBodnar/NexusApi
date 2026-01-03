using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.Models;
using DevApi.Services.Llm;
using DevApi.Services.Email;

namespace DevApi.Services;

/// <summary>
/// Core automation service for Nuclear Option / AI Autopilot
/// Handles scheduling, execution, and management of automated actions
/// </summary>
public class AutomationService
{
    private readonly AppDbContext _db;
    private readonly LlmRouterService _llm;
    private readonly EmailRouterService _emailService;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<AutomationService> _logger;

    public AutomationService(
        AppDbContext db,
        LlmRouterService llm,
        EmailRouterService emailService,
        IHttpClientFactory httpClientFactory,
        ILogger<AutomationService> logger)
    {
        _db = db;
        _llm = llm;
        _emailService = emailService;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    #region Automation Configuration

    /// <summary>
    /// Get or create automation config for a campaign
    /// </summary>
    public async Task<CampaignAutomation> GetOrCreateAutomationAsync(string campaignId)
    {
        var automation = await _db.CampaignAutomations
            .FirstOrDefaultAsync(a => a.CampaignId == campaignId);

        if (automation == null)
        {
            automation = new CampaignAutomation { CampaignId = campaignId };
            _db.CampaignAutomations.Add(automation);
            await _db.SaveChangesAsync();
        }

        return automation;
    }

    /// <summary>
    /// Update automation settings
    /// </summary>
    public async Task<CampaignAutomation> UpdateAutomationAsync(string campaignId, Action<CampaignAutomation> update)
    {
        var automation = await GetOrCreateAutomationAsync(campaignId);
        update(automation);
        automation.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return automation;
    }

    /// <summary>
    /// Toggle automation mode (Manual/Assisted/Autopilot)
    /// </summary>
    public async Task<CampaignAutomation> SetModeAsync(string campaignId, AutomationMode mode)
    {
        return await UpdateAutomationAsync(campaignId, a => a.Mode = mode);
    }

    /// <summary>
    /// Pause/resume automation
    /// </summary>
    public async Task<CampaignAutomation> SetPausedAsync(string campaignId, bool paused, string? userId = null, string? reason = null)
    {
        return await UpdateAutomationAsync(campaignId, a =>
        {
            a.IsPaused = paused;
            if (paused)
            {
                a.PausedAt = DateTime.UtcNow;
                a.PausedBy = userId;
                a.PauseReason = reason;
            }
            else
            {
                a.PausedAt = null;
                a.PausedBy = null;
                a.PauseReason = null;
            }
        });
    }

    #endregion

    #region Action Management

    /// <summary>
    /// Queue a new automation action
    /// </summary>
    public async Task<AutomationAction> QueueActionAsync(
        string campaignId,
        AutomationActionType type,
        string? leadId = null,
        string? personaId = null,
        string? templateId = null,
        object? inputData = null,
        DateTime? scheduledAt = null,
        bool requiresApproval = false)
    {
        var action = new AutomationAction
        {
            CampaignId = campaignId,
            Type = type,
            LeadId = leadId,
            PersonaId = personaId,
            TemplateId = templateId,
            InputData = inputData != null ? JsonSerializer.Serialize(inputData) : "{}",
            ScheduledAt = scheduledAt ?? DateTime.UtcNow,
            RequiresApproval = requiresApproval,
            Status = requiresApproval ? AutomationActionStatus.AwaitingApproval : AutomationActionStatus.Pending
        };

        _db.AutomationActions.Add(action);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Queued {Type} action for campaign {CampaignId}", type, campaignId);

        return action;
    }

    /// <summary>
    /// Get pending actions for a campaign
    /// </summary>
    public async Task<List<AutomationAction>> GetPendingActionsAsync(string campaignId, int limit = 50)
    {
        return await _db.AutomationActions
            .Where(a => a.CampaignId == campaignId && a.Status == AutomationActionStatus.Pending)
            .OrderBy(a => a.ScheduledAt)
            .Take(limit)
            .ToListAsync();
    }

    /// <summary>
    /// Get actions awaiting approval (Assisted mode)
    /// </summary>
    public async Task<List<AutomationAction>> GetActionsAwaitingApprovalAsync(string campaignId)
    {
        return await _db.AutomationActions
            .Where(a => a.CampaignId == campaignId && a.Status == AutomationActionStatus.AwaitingApproval)
            .OrderBy(a => a.CreatedAt)
            .ToListAsync();
    }

    /// <summary>
    /// Approve an action (Assisted mode)
    /// </summary>
    public async Task<AutomationAction?> ApproveActionAsync(string actionId, string userId, string? modifiedContent = null)
    {
        var action = await _db.AutomationActions.FindAsync(actionId);
        if (action == null || action.Status != AutomationActionStatus.AwaitingApproval)
            return null;

        action.Status = AutomationActionStatus.Pending;
        action.ApprovedBy = userId;
        action.ApprovedAt = DateTime.UtcNow;

        if (modifiedContent != null)
        {
            action.GeneratedContent = modifiedContent;
        }

        await _db.SaveChangesAsync();

        _logger.LogInformation("Action {ActionId} approved by user {UserId}", actionId, userId);

        return action;
    }

    /// <summary>
    /// Reject an action (Assisted mode)
    /// </summary>
    public async Task<AutomationAction?> RejectActionAsync(string actionId, string userId, string? reason = null)
    {
        var action = await _db.AutomationActions.FindAsync(actionId);
        if (action == null || action.Status != AutomationActionStatus.AwaitingApproval)
            return null;

        action.Status = AutomationActionStatus.Rejected;
        action.ApprovedBy = userId;
        action.ApprovedAt = DateTime.UtcNow;
        action.RejectionReason = reason;

        await _db.SaveChangesAsync();

        _logger.LogInformation("Action {ActionId} rejected by user {UserId}: {Reason}", actionId, userId, reason);

        return action;
    }

    /// <summary>
    /// Cancel pending actions
    /// </summary>
    public async Task<int> CancelPendingActionsAsync(string campaignId)
    {
        var actions = await _db.AutomationActions
            .Where(a => a.CampaignId == campaignId &&
                       (a.Status == AutomationActionStatus.Pending ||
                        a.Status == AutomationActionStatus.AwaitingApproval))
            .ToListAsync();

        foreach (var action in actions)
        {
            action.Status = AutomationActionStatus.Cancelled;
        }

        await _db.SaveChangesAsync();

        return actions.Count;
    }

    #endregion

    #region Execution

    /// <summary>
    /// Execute the next pending action for a campaign
    /// </summary>
    public async Task<AutomationAction?> ExecuteNextActionAsync(string campaignId)
    {
        var automation = await _db.CampaignAutomations
            .FirstOrDefaultAsync(a => a.CampaignId == campaignId);

        if (automation == null || automation.IsPaused || automation.Mode == AutomationMode.Manual)
            return null;

        // Check rate limits
        if (!CanSendEmail(automation))
            return null;

        // Get next action
        var action = await _db.AutomationActions
            .Where(a => a.CampaignId == campaignId &&
                       a.Status == AutomationActionStatus.Pending &&
                       (a.ScheduledAt == null || a.ScheduledAt <= DateTime.UtcNow))
            .OrderBy(a => a.ScheduledAt)
            .FirstOrDefaultAsync();

        if (action == null)
            return null;

        // Execute action
        action.Status = AutomationActionStatus.Running;
        action.StartedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        try
        {
            await ExecuteActionAsync(action, automation);
            action.Status = AutomationActionStatus.Completed;
            action.CompletedAt = DateTime.UtcNow;

            // Update stats
            if (action.Type == AutomationActionType.Email || action.Type == AutomationActionType.FollowUp)
            {
                automation.EmailsSentToday++;
                automation.EmailsSentThisHour++;
                automation.LastEmailSentAt = DateTime.UtcNow;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to execute action {ActionId}", action.Id);
            action.Status = AutomationActionStatus.Failed;
            action.Error = ex.Message;
            action.RetryCount++;

            // Re-queue if retries available
            if (action.RetryCount < action.MaxRetries)
            {
                action.Status = AutomationActionStatus.Pending;
                action.ScheduledAt = DateTime.UtcNow.AddMinutes(5 * action.RetryCount);
            }
        }

        automation.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return action;
    }

    private async Task ExecuteActionAsync(AutomationAction action, CampaignAutomation automation)
    {
        switch (action.Type)
        {
            case AutomationActionType.Email:
            case AutomationActionType.FollowUp:
                await ExecuteEmailActionAsync(action, automation);
                break;

            case AutomationActionType.Score:
                await ExecuteScoreActionAsync(action);
                break;

            case AutomationActionType.Scrape:
                await ExecuteScrapeActionAsync(action, automation);
                break;

            case AutomationActionType.Qualify:
            case AutomationActionType.Reject:
                await ExecuteQualificationActionAsync(action);
                break;

            case AutomationActionType.Research:
                await ExecuteResearchActionAsync(action);
                break;

            default:
                throw new NotImplementedException($"Action type {action.Type} not implemented");
        }
    }

    private async Task ExecuteEmailActionAsync(AutomationAction action, CampaignAutomation automation)
    {
        if (string.IsNullOrEmpty(action.LeadId))
            throw new InvalidOperationException("LeadId required for email action");

        var lead = await _db.Leads
            .Include(l => l.Campaign)
            .FirstOrDefaultAsync(l => l.Id == action.LeadId);
        if (lead == null)
            throw new InvalidOperationException($"Lead {action.LeadId} not found");

        // Get persona for sending
        var personaId = action.PersonaId;
        if (string.IsNullOrEmpty(personaId))
        {
            // Use lead's assigned persona or get first available
            personaId = lead.PersonaId ?? await _db.Personas
                .Where(p => p.IsActive)
                .Select(p => p.Id)
                .FirstOrDefaultAsync();
        }

        if (string.IsNullOrEmpty(personaId))
            throw new InvalidOperationException("No persona available for sending email");

        // Generate email content if not already generated
        string emailContent = action.GeneratedContent ?? await GenerateEmailContentAsync(action, lead);

        // Parse subject and body from generated content
        var (subject, htmlBody) = ParseEmailContent(emailContent, lead, action.Type);

        // Get app ID from campaign
        var appId = lead.Campaign?.AppId;
        if (string.IsNullOrEmpty(appId))
            throw new InvalidOperationException("Campaign has no associated app");

        // Actually send the email via EmailRouterService
        var result = await _emailService.SendAsPersonaAsync(
            appId: appId,
            personaId: personaId,
            leadId: lead.Id,
            campaignId: lead.CampaignId,
            toEmail: lead.Email,
            toName: lead.Name ?? $"{lead.FirstName} {lead.LastName}".Trim(),
            subject: subject,
            htmlBody: htmlBody);

        if (!result.Success)
        {
            throw new InvalidOperationException($"Failed to send email: {result.Error}");
        }

        _logger.LogInformation("Sent {Type} email to {Email} (MessageId: {MessageId})",
            action.Type, lead.Email, result.MessageId);

        // Update lead
        lead.Status = "contacted";
        lead.EmailsSent++;
        lead.LastContactedAt = DateTime.UtcNow;
        lead.FollowUpCount = action.Type == AutomationActionType.FollowUp
            ? lead.FollowUpCount + 1
            : lead.FollowUpCount;

        // Update campaign stats
        if (lead.Campaign != null)
        {
            lead.Campaign.ContactedLeads++;
        }

        action.OutputData = JsonSerializer.Serialize(new
        {
            emailSent = true,
            messageId = result.MessageId,
            subject,
            sentAt = DateTime.UtcNow
        });
    }

    private (string subject, string htmlBody) ParseEmailContent(string content, AgentLead lead, AutomationActionType type)
    {
        // Try to extract subject from content (format: "Subject: ...\n\nBody...")
        var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        string subject;
        string body;

        if (lines.Length > 0 && lines[0].StartsWith("Subject:", StringComparison.OrdinalIgnoreCase))
        {
            subject = lines[0].Substring(8).Trim();
            body = string.Join("\n", lines.Skip(1)).Trim();
        }
        else
        {
            // Generate a subject based on action type
            subject = type == AutomationActionType.FollowUp
                ? $"Following up - {lead.Company}"
                : $"Quick question for {lead.FirstName ?? "you"}";
            body = content;
        }

        // Convert plain text to HTML
        var htmlBody = $@"
<div style=""font-family: Arial, sans-serif; font-size: 14px; line-height: 1.6; color: #333;"">
    {body.Replace("\n\n", "</p><p>").Replace("\n", "<br/>")}
</div>";

        return (subject, htmlBody);
    }

    private async Task<string> GenerateEmailContentAsync(AutomationAction action, AgentLead lead)
    {
        var inputData = JsonSerializer.Deserialize<Dictionary<string, object>>(action.InputData) ?? new();

        var prompt = $@"Generate a personalized cold outreach email for:
Name: {lead.Name}
Company: {lead.Company}
Title: {lead.Title}
Email: {lead.Email}

Context: {inputData.GetValueOrDefault("context", "Sales outreach")}

Keep it brief, professional, and personalized. Include a clear call-to-action.";

        var response = await _llm.CompleteAsync(null, new LlmRequest
        {
            Messages = new List<LlmMessage>
            {
                new() { Role = "user", Content = prompt }
            },
            MaxTokens = 500
        });

        action.GeneratedContent = response.Content ?? "";
        action.AiReasoning = "Generated personalized email based on lead information";

        return response.Content ?? "";
    }

    private async Task ExecuteScoreActionAsync(AutomationAction action)
    {
        if (string.IsNullOrEmpty(action.LeadId))
            throw new InvalidOperationException("LeadId required for score action");

        var lead = await _db.Leads.FindAsync(action.LeadId);
        if (lead == null)
            throw new InvalidOperationException($"Lead {action.LeadId} not found");

        var prompt = $@"Score this lead from 0-100 based on fit and likelihood to convert:
Name: {lead.Name}
Company: {lead.Company}
Title: {lead.Title}
Industry: {lead.Industry}
Company Size: {lead.CompanySize}
Website: {lead.Website}

Respond with JSON: {{ ""score"": <number>, ""reasoning"": ""<explanation>"" }}";

        var response = await _llm.CompleteAsync(null, new LlmRequest
        {
            Messages = new List<LlmMessage>
            {
                new() { Role = "user", Content = prompt }
            },
            MaxTokens = 200
        });

        try
        {
            var result = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(response.Content ?? "{}");
            var score = result?["score"].GetInt32() ?? 50;
            var reasoning = result?["reasoning"].GetString() ?? "";

            lead.Score = score;
            action.OutputData = response.Content ?? "{}";
            action.AiReasoning = reasoning;
        }
        catch
        {
            lead.Score = 50;
            action.OutputData = JsonSerializer.Serialize(new { error = "Failed to parse score" });
        }
    }

    private async Task ExecuteScrapeActionAsync(AutomationAction action, CampaignAutomation automation)
    {
        var inputData = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(action.InputData) ?? new();
        var scrapeSources = JsonSerializer.Deserialize<List<string>>(automation.ScrapeSources) ?? new();
        var scrapeCriteria = automation.ScrapeCriteria;

        var leadsScraped = new List<AgentLead>();
        var errors = new List<string>();

        foreach (var source in scrapeSources)
        {
            try
            {
                var sourceLeads = source.ToLower() switch
                {
                    "apollo" => await ScrapeApolloAsync(scrapeCriteria, automation.MaxLeadsPerScrape),
                    "linkedin" => await ScrapeLinkedInAsync(scrapeCriteria, automation.MaxLeadsPerScrape),
                    "hunter" => await ScrapeHunterAsync(scrapeCriteria, automation.MaxLeadsPerScrape),
                    "clearbit" => await ScrapeClearbitAsync(scrapeCriteria, automation.MaxLeadsPerScrape),
                    _ => await ScrapeGenericAsync(source, scrapeCriteria, automation.MaxLeadsPerScrape)
                };

                leadsScraped.AddRange(sourceLeads);

                if (leadsScraped.Count >= automation.MaxLeadsPerScrape)
                    break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to scrape from {Source}", source);
                errors.Add($"{source}: {ex.Message}");
            }
        }

        // Add scraped leads to the campaign
        foreach (var lead in leadsScraped.Take(automation.MaxLeadsPerScrape))
        {
            lead.CampaignId = automation.CampaignId;
            lead.Source = "scrape";
            lead.Status = "new";
            _db.Leads.Add(lead);
        }

        // Update campaign stats
        var campaign = await _db.Campaigns.FindAsync(automation.CampaignId);
        if (campaign != null)
        {
            campaign.TotalLeads += leadsScraped.Count;
        }

        // Update automation last scrape time
        automation.LastScrapeAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        _logger.LogInformation("Scraped {Count} leads from {Sources} for campaign {CampaignId}",
            leadsScraped.Count, string.Join(", ", scrapeSources), automation.CampaignId);

        action.OutputData = JsonSerializer.Serialize(new
        {
            leadsScraped = leadsScraped.Count,
            sources = scrapeSources,
            errors = errors.Any() ? errors : null,
            scrapedAt = DateTime.UtcNow
        });
    }

    private async Task<List<AgentLead>> ScrapeApolloAsync(string? criteria, int maxLeads)
    {
        // Apollo.io API integration
        // In production, use actual Apollo API key from configuration
        var leads = new List<AgentLead>();

        try
        {
            var criteriaObj = !string.IsNullOrEmpty(criteria)
                ? JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(criteria)
                : new Dictionary<string, JsonElement>();

            // Use LLM to generate mock leads based on criteria (for demo)
            // In production, replace with actual Apollo API call
            var prompt = $@"Generate {Math.Min(maxLeads, 5)} realistic B2B lead profiles as JSON array.
Criteria: {criteria ?? "technology companies, VP+ titles"}
Format: [{{""firstName"": ""..."", ""lastName"": ""..."", ""email"": ""..."", ""company"": ""..."", ""title"": ""..."", ""linkedInUrl"": ""..."", ""location"": ""...""}}]
Only return the JSON array, no other text.";

            var response = await _llm.CompleteAsync(null, new LlmRequest
            {
                Messages = new List<LlmMessage> { new() { Role = "user", Content = prompt } },
                MaxTokens = 1000
            });

            if (!string.IsNullOrEmpty(response.Content))
            {
                // Extract JSON from response
                var jsonMatch = Regex.Match(response.Content, @"\[.*\]", RegexOptions.Singleline);
                if (jsonMatch.Success)
                {
                    var leadsData = JsonSerializer.Deserialize<List<Dictionary<string, string>>>(jsonMatch.Value);
                    if (leadsData != null)
                    {
                        foreach (var data in leadsData)
                        {
                            leads.Add(new AgentLead
                            {
                                FirstName = data.GetValueOrDefault("firstName", ""),
                                LastName = data.GetValueOrDefault("lastName", ""),
                                Email = data.GetValueOrDefault("email", ""),
                                Company = data.GetValueOrDefault("company", ""),
                                Title = data.GetValueOrDefault("title", ""),
                                LinkedInUrl = data.GetValueOrDefault("linkedInUrl"),
                                Location = data.GetValueOrDefault("location")
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Apollo scraping failed");
        }

        return leads;
    }

    private async Task<List<AgentLead>> ScrapeLinkedInAsync(string? criteria, int maxLeads)
    {
        // LinkedIn Sales Navigator integration
        // Note: LinkedIn has strict ToS - use official API or approved partners only
        _logger.LogInformation("LinkedIn scraping requires Sales Navigator API access");
        return await ScrapeApolloAsync(criteria, maxLeads); // Fallback to Apollo-style for demo
    }

    private async Task<List<AgentLead>> ScrapeHunterAsync(string? criteria, int maxLeads)
    {
        // Hunter.io API integration for email finding
        _logger.LogInformation("Hunter.io scraping - email enrichment");
        return await ScrapeApolloAsync(criteria, maxLeads); // Fallback for demo
    }

    private async Task<List<AgentLead>> ScrapeClearbitAsync(string? criteria, int maxLeads)
    {
        // Clearbit API integration for company/person enrichment
        _logger.LogInformation("Clearbit scraping - company enrichment");
        return await ScrapeApolloAsync(criteria, maxLeads); // Fallback for demo
    }

    private async Task<List<AgentLead>> ScrapeGenericAsync(string source, string? criteria, int maxLeads)
    {
        _logger.LogInformation("Generic scraping from {Source}", source);
        return await ScrapeApolloAsync(criteria, maxLeads); // Fallback for demo
    }

    private async Task ExecuteQualificationActionAsync(AutomationAction action)
    {
        if (string.IsNullOrEmpty(action.LeadId))
            throw new InvalidOperationException("LeadId required for qualification action");

        var lead = await _db.Leads.FindAsync(action.LeadId);
        if (lead == null)
            throw new InvalidOperationException($"Lead {action.LeadId} not found");

        lead.Status = action.Type == AutomationActionType.Qualify ? "qualified" : "rejected";
        action.OutputData = JsonSerializer.Serialize(new { newStatus = lead.Status });
    }

    private async Task ExecuteResearchActionAsync(AutomationAction action)
    {
        if (string.IsNullOrEmpty(action.LeadId))
            throw new InvalidOperationException("LeadId required for research action");

        var lead = await _db.Leads
            .Include(l => l.Campaign)
            .FirstOrDefaultAsync(l => l.Id == action.LeadId);

        if (lead == null)
            throw new InvalidOperationException($"Lead {action.LeadId} not found");

        var enrichmentData = new Dictionary<string, object>();

        // 1. Research company information using LLM
        var companyResearch = await ResearchCompanyAsync(lead);
        if (companyResearch != null)
        {
            enrichmentData["company"] = companyResearch;

            // Update lead with enriched data
            if (companyResearch.TryGetValue("industry", out var industry))
                lead.Industry = industry.ToString();
            if (companyResearch.TryGetValue("size", out var size))
                lead.CompanySize = size.ToString();
            if (companyResearch.TryGetValue("website", out var website))
                lead.Website = website.ToString();
        }

        // 2. Research person/contact information
        var personResearch = await ResearchPersonAsync(lead);
        if (personResearch != null)
        {
            enrichmentData["person"] = personResearch;

            // Update lead with enriched data
            if (personResearch.TryGetValue("bio", out var bio))
                lead.Notes = $"{lead.Notes}\n\nBio: {bio}".Trim();
        }

        // 3. Find pain points and talking points
        var insights = await GenerateInsightsAsync(lead, companyResearch, personResearch);
        if (insights != null)
        {
            enrichmentData["insights"] = insights;

            // Add insights to notes
            if (insights.TryGetValue("painPoints", out var painPoints))
                lead.Notes = $"{lead.Notes}\n\nPain Points: {painPoints}".Trim();
            if (insights.TryGetValue("talkingPoints", out var talkingPoints))
                lead.Notes = $"{lead.Notes}\n\nTalking Points: {talkingPoints}".Trim();
        }

        // Update lead status to researched
        lead.Status = lead.Status == "new" ? "researched" : lead.Status;
        lead.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        _logger.LogInformation("Researched and enriched lead {LeadId} ({Name} at {Company})",
            lead.Id, lead.Name, lead.Company);

        action.AiReasoning = "Enriched lead with company and person research, generated insights";
        action.OutputData = JsonSerializer.Serialize(new
        {
            enriched = true,
            data = enrichmentData,
            researchedAt = DateTime.UtcNow
        });
    }

    private async Task<Dictionary<string, object>?> ResearchCompanyAsync(AgentLead lead)
    {
        if (string.IsNullOrEmpty(lead.Company))
            return null;

        try
        {
            var prompt = $@"Research this company and return JSON with key information:
Company: {lead.Company}
Website: {lead.Website ?? "unknown"}

Return JSON format:
{{
  ""industry"": ""..."",
  ""size"": ""..."",
  ""description"": ""..."",
  ""recentNews"": ""..."",
  ""technologies"": [""...""],
  ""competitors"": [""...""]
}}
Only return the JSON object, no other text.";

            var response = await _llm.CompleteAsync(null, new LlmRequest
            {
                Messages = new List<LlmMessage> { new() { Role = "user", Content = prompt } },
                MaxTokens = 500
            });

            if (!string.IsNullOrEmpty(response.Content))
            {
                var jsonMatch = Regex.Match(response.Content, @"\{.*\}", RegexOptions.Singleline);
                if (jsonMatch.Success)
                {
                    return JsonSerializer.Deserialize<Dictionary<string, object>>(jsonMatch.Value);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to research company {Company}", lead.Company);
        }

        return null;
    }

    private async Task<Dictionary<string, object>?> ResearchPersonAsync(AgentLead lead)
    {
        try
        {
            var prompt = $@"Research this professional and return JSON with key information:
Name: {lead.Name}
Title: {lead.Title}
Company: {lead.Company}
LinkedIn: {lead.LinkedInUrl ?? "not provided"}

Return JSON format:
{{
  ""bio"": ""..."",
  ""background"": ""..."",
  ""interests"": [""...""],
  ""commonGround"": ""...""
}}
Only return the JSON object, no other text.";

            var response = await _llm.CompleteAsync(null, new LlmRequest
            {
                Messages = new List<LlmMessage> { new() { Role = "user", Content = prompt } },
                MaxTokens = 400
            });

            if (!string.IsNullOrEmpty(response.Content))
            {
                var jsonMatch = Regex.Match(response.Content, @"\{.*\}", RegexOptions.Singleline);
                if (jsonMatch.Success)
                {
                    return JsonSerializer.Deserialize<Dictionary<string, object>>(jsonMatch.Value);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to research person {Name}", lead.Name);
        }

        return null;
    }

    private async Task<Dictionary<string, object>?> GenerateInsightsAsync(
        AgentLead lead,
        Dictionary<string, object>? companyData,
        Dictionary<string, object>? personData)
    {
        try
        {
            var prompt = $@"Based on this lead information, generate actionable sales insights:

Lead: {lead.Name}, {lead.Title} at {lead.Company}
Industry: {lead.Industry ?? "unknown"}
Company Info: {JsonSerializer.Serialize(companyData ?? new Dictionary<string, object>())}
Person Info: {JsonSerializer.Serialize(personData ?? new Dictionary<string, object>())}

Return JSON format:
{{
  ""painPoints"": ""Likely pain points based on role and industry"",
  ""talkingPoints"": ""Key talking points for outreach"",
  ""approach"": ""Recommended outreach approach"",
  ""timing"": ""Best time to reach out""
}}
Only return the JSON object, no other text.";

            var response = await _llm.CompleteAsync(null, new LlmRequest
            {
                Messages = new List<LlmMessage> { new() { Role = "user", Content = prompt } },
                MaxTokens = 400
            });

            if (!string.IsNullOrEmpty(response.Content))
            {
                var jsonMatch = Regex.Match(response.Content, @"\{.*\}", RegexOptions.Singleline);
                if (jsonMatch.Success)
                {
                    return JsonSerializer.Deserialize<Dictionary<string, object>>(jsonMatch.Value);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to generate insights for lead {LeadId}", lead.Id);
        }

        return null;
    }

    #endregion

    #region Rate Limiting

    private bool CanSendEmail(CampaignAutomation automation)
    {
        // Check daily limit
        if (automation.EmailsSentToday >= GetEffectiveDailyLimit(automation))
            return false;

        // Check hourly limit
        if (automation.EmailsSentThisHour >= automation.HourlyEmailLimit)
            return false;

        // Check sending window
        var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,
            TimeZoneInfo.FindSystemTimeZoneById(automation.Timezone));

        if (now.Hour < automation.SendingStartHour || now.Hour >= automation.SendingEndHour)
            return false;

        // Check active days
        var activeDays = JsonSerializer.Deserialize<List<string>>(automation.ActiveDays) ?? new();
        var dayAbbrev = now.DayOfWeek.ToString().Substring(0, 3);
        if (!activeDays.Contains(dayAbbrev))
            return false;

        // Check cooldown
        if (automation.LastEmailSentAt.HasValue)
        {
            var cooldownEnd = automation.LastEmailSentAt.Value.AddMinutes(automation.CooldownMinutes);
            if (DateTime.UtcNow < cooldownEnd)
                return false;
        }

        return true;
    }

    private int GetEffectiveDailyLimit(CampaignAutomation automation)
    {
        if (!automation.RampUpEnabled)
            return automation.DailyEmailLimit;

        // Calculate ramp-up day
        var daysSinceCreation = (DateTime.UtcNow - automation.CreatedAt).Days;
        var rampUpLimit = automation.RampUpStartLimit + (daysSinceCreation * automation.RampUpIncreasePerDay);

        return Math.Min(rampUpLimit, automation.DailyEmailLimit);
    }

    /// <summary>
    /// Reset hourly counters (called by background job)
    /// </summary>
    public async Task ResetHourlyCountersAsync()
    {
        var automations = await _db.CampaignAutomations.ToListAsync();
        foreach (var automation in automations)
        {
            automation.EmailsSentThisHour = 0;
        }
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Reset daily counters (called by background job)
    /// </summary>
    public async Task ResetDailyCountersAsync()
    {
        var automations = await _db.CampaignAutomations.ToListAsync();
        foreach (var automation in automations)
        {
            automation.EmailsSentToday = 0;
            automation.EmailsSentThisHour = 0;
        }
        await _db.SaveChangesAsync();
    }

    #endregion

    #region Statistics

    /// <summary>
    /// Get automation statistics for a campaign
    /// </summary>
    public async Task<AutomationStats> GetStatsAsync(string campaignId)
    {
        var automation = await _db.CampaignAutomations
            .FirstOrDefaultAsync(a => a.CampaignId == campaignId);

        if (automation == null)
            return new AutomationStats();

        var actionCounts = await _db.AutomationActions
            .Where(a => a.CampaignId == campaignId)
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        var todayActions = await _db.AutomationActions
            .Where(a => a.CampaignId == campaignId &&
                       a.CreatedAt >= DateTime.UtcNow.Date)
            .CountAsync();

        return new AutomationStats
        {
            Mode = automation.Mode,
            IsPaused = automation.IsPaused,
            EmailsSentToday = automation.EmailsSentToday,
            EmailsSentThisHour = automation.EmailsSentThisHour,
            DailyLimit = GetEffectiveDailyLimit(automation),
            HourlyLimit = automation.HourlyEmailLimit,
            PendingActions = actionCounts.FirstOrDefault(c => c.Status == AutomationActionStatus.Pending)?.Count ?? 0,
            AwaitingApproval = actionCounts.FirstOrDefault(c => c.Status == AutomationActionStatus.AwaitingApproval)?.Count ?? 0,
            CompletedToday = todayActions,
            FailedActions = actionCounts.FirstOrDefault(c => c.Status == AutomationActionStatus.Failed)?.Count ?? 0,
            LastEmailSentAt = automation.LastEmailSentAt,
            NextScheduledAction = automation.NextScheduledAction
        };
    }

    #endregion
}

public class AutomationStats
{
    public AutomationMode Mode { get; set; }
    public bool IsPaused { get; set; }
    public int EmailsSentToday { get; set; }
    public int EmailsSentThisHour { get; set; }
    public int DailyLimit { get; set; }
    public int HourlyLimit { get; set; }
    public int PendingActions { get; set; }
    public int AwaitingApproval { get; set; }
    public int CompletedToday { get; set; }
    public int FailedActions { get; set; }
    public DateTime? LastEmailSentAt { get; set; }
    public DateTime? NextScheduledAction { get; set; }
}
