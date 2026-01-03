using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.Models;
using DevApi.Services.Llm;

namespace DevApi.Services;

/// <summary>
/// Service for managing email templates with AI generation capabilities
/// </summary>
public interface IEmailTemplateService
{
    Task<List<EmailTemplate>> GetTemplatesAsync(string appId, string? category = null);
    Task<EmailTemplate?> GetTemplateAsync(string id);
    Task<EmailTemplate> CreateTemplateAsync(CreateTemplateRequest request);
    Task<EmailTemplate?> UpdateTemplateAsync(string id, UpdateTemplateRequest request);
    Task<bool> DeleteTemplateAsync(string id);
    Task<EmailTemplate> GenerateTemplateAsync(GenerateTemplateRequest request);
    Task<string> PreviewTemplateAsync(string templateId, Dictionary<string, string> variables);
    Task<EmailTemplate?> CloneTemplateAsync(string id, string newName);
    Task IncrementStatsAsync(string templateId, string statType);
}

public class EmailTemplateService : IEmailTemplateService
{
    private readonly AppDbContext _db;
    private readonly LlmRouterService _llm;
    private readonly ILogger<EmailTemplateService> _logger;

    public EmailTemplateService(
        AppDbContext db,
        LlmRouterService llm,
        ILogger<EmailTemplateService> logger)
    {
        _db = db;
        _llm = llm;
        _logger = logger;
    }

    public async Task<List<EmailTemplate>> GetTemplatesAsync(string appId, string? category = null)
    {
        var query = _db.EmailTemplates
            .Where(t => t.AppId == appId);

        if (!string.IsNullOrEmpty(category))
        {
            query = query.Where(t => t.Category == category);
        }

        return await query
            .AsNoTracking()
            .OrderByDescending(t => t.UpdatedAt)
            .ToListAsync();
    }

    public async Task<EmailTemplate?> GetTemplateAsync(string id)
    {
        return await _db.EmailTemplates.FindAsync(id);
    }

    public async Task<EmailTemplate> CreateTemplateAsync(CreateTemplateRequest request)
    {
        var template = new EmailTemplate
        {
            AppId = request.AppId,
            CampaignId = request.CampaignId,
            Name = request.Name,
            Category = request.Category ?? "custom",
            Subject = request.Subject,
            Body = request.Body,
            PlainTextBody = request.PlainTextBody,
            Variables = request.Variables,
            CreatedBy = request.CreatedBy
        };

        _db.EmailTemplates.Add(template);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Created email template {TemplateId} for app {AppId}", template.Id, request.AppId);
        return template;
    }

    public async Task<EmailTemplate?> UpdateTemplateAsync(string id, UpdateTemplateRequest request)
    {
        var template = await _db.EmailTemplates.FindAsync(id);
        if (template == null) return null;

        if (request.Name != null) template.Name = request.Name;
        if (request.Category != null) template.Category = request.Category;
        if (request.Subject != null) template.Subject = request.Subject;
        if (request.Body != null) template.Body = request.Body;
        if (request.PlainTextBody != null) template.PlainTextBody = request.PlainTextBody;
        if (request.Variables != null) template.Variables = request.Variables;
        if (request.IsActive.HasValue) template.IsActive = request.IsActive.Value;
        if (request.IsAbTestEnabled.HasValue) template.IsAbTestEnabled = request.IsAbTestEnabled.Value;
        if (request.SubjectVariantA != null) template.SubjectVariantA = request.SubjectVariantA;
        if (request.SubjectVariantB != null) template.SubjectVariantB = request.SubjectVariantB;

        template.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        _logger.LogInformation("Updated email template {TemplateId}", id);
        return template;
    }

    public async Task<bool> DeleteTemplateAsync(string id)
    {
        var template = await _db.EmailTemplates.FindAsync(id);
        if (template == null) return false;

        _db.EmailTemplates.Remove(template);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Deleted email template {TemplateId}", id);
        return true;
    }

    public async Task<EmailTemplate> GenerateTemplateAsync(GenerateTemplateRequest request)
    {
        var prompt = $@"Generate a professional {request.Category} email template for B2B sales outreach.

Context:
- Purpose: {request.Purpose}
- Target Audience: {request.TargetAudience ?? "Business professionals"}
- Tone: {request.Tone ?? "Professional yet personable"}
- Key Points: {request.KeyPoints ?? "Value proposition"}

Requirements:
1. Subject line should be compelling and under 60 characters
2. Body should be concise (150-250 words)
3. Include clear call-to-action
4. Use placeholders: {{{{firstName}}}}, {{{{company}}}}, {{{{title}}}}
5. Format body as clean HTML

Respond ONLY with valid JSON:
{{
  ""subject"": ""<subject line>"",
  ""body"": ""<HTML email body>"",
  ""plainText"": ""<plain text version>"",
  ""variables"": [""firstName"", ""company"", ""title""]
}}";

        try
        {
            var response = await _llm.CompleteAsync(null, new LlmRequest
            {
                Messages = new List<LlmMessage>
                {
                    new() { Role = "user", Content = prompt }
                },
                MaxTokens = 1000,
                Temperature = 0.7f
            });

            if (string.IsNullOrEmpty(response.Content))
            {
                throw new Exception("No response from AI");
            }

            var result = System.Text.Json.JsonSerializer.Deserialize<GeneratedTemplateResult>(
                response.Content,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (result == null)
            {
                throw new Exception("Failed to parse AI response");
            }

            var template = new EmailTemplate
            {
                AppId = request.AppId,
                CampaignId = request.CampaignId,
                Name = request.Name ?? $"Generated {request.Category} Template",
                Category = request.Category,
                Subject = result.Subject,
                Body = result.Body,
                PlainTextBody = result.PlainText,
                Variables = System.Text.Json.JsonSerializer.Serialize(result.Variables),
                CreatedBy = request.CreatedBy
            };

            _db.EmailTemplates.Add(template);
            await _db.SaveChangesAsync();

            _logger.LogInformation("Generated email template {TemplateId} using AI", template.Id);
            return template;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to generate email template");
            throw;
        }
    }

    public async Task<string> PreviewTemplateAsync(string templateId, Dictionary<string, string> variables)
    {
        var template = await _db.EmailTemplates.FindAsync(templateId);
        if (template == null)
        {
            throw new ArgumentException("Template not found");
        }

        var preview = template.Body;
        foreach (var (key, value) in variables)
        {
            preview = preview.Replace($"{{{{{key}}}}}", value);
            preview = preview.Replace($"{{{{{{key}}}}}}", value); // Double braces format
        }

        return preview;
    }

    public async Task<EmailTemplate?> CloneTemplateAsync(string id, string newName)
    {
        var original = await _db.EmailTemplates.FindAsync(id);
        if (original == null) return null;

        var clone = new EmailTemplate
        {
            AppId = original.AppId,
            CampaignId = original.CampaignId,
            Name = newName,
            Category = original.Category,
            Subject = original.Subject,
            Body = original.Body,
            PlainTextBody = original.PlainTextBody,
            Variables = original.Variables,
            IsAbTestEnabled = original.IsAbTestEnabled,
            SubjectVariantA = original.SubjectVariantA,
            SubjectVariantB = original.SubjectVariantB,
            CreatedBy = original.CreatedBy
        };

        _db.EmailTemplates.Add(clone);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Cloned email template {OriginalId} to {CloneId}", id, clone.Id);
        return clone;
    }

    public async Task IncrementStatsAsync(string templateId, string statType)
    {
        var template = await _db.EmailTemplates.FindAsync(templateId);
        if (template == null) return;

        switch (statType.ToLower())
        {
            case "sent":
                template.TimesSent++;
                break;
            case "opened":
                template.TimesOpened++;
                break;
            case "clicked":
                template.TimesClicked++;
                break;
            case "replied":
                template.TimesReplied++;
                break;
        }

        await _db.SaveChangesAsync();
    }
}

// DTOs
public class CreateTemplateRequest
{
    public string AppId { get; set; } = "";
    public string? CampaignId { get; set; }
    public string Name { get; set; } = "";
    public string? Category { get; set; }
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public string? PlainTextBody { get; set; }
    public string? Variables { get; set; }
    public string? CreatedBy { get; set; }
}

public class UpdateTemplateRequest
{
    public string? Name { get; set; }
    public string? Category { get; set; }
    public string? Subject { get; set; }
    public string? Body { get; set; }
    public string? PlainTextBody { get; set; }
    public string? Variables { get; set; }
    public bool? IsActive { get; set; }
    public bool? IsAbTestEnabled { get; set; }
    public string? SubjectVariantA { get; set; }
    public string? SubjectVariantB { get; set; }
}

public class GenerateTemplateRequest
{
    public string AppId { get; set; } = "";
    public string? CampaignId { get; set; }
    public string? Name { get; set; }
    public string Category { get; set; } = "cold_outreach";
    public string Purpose { get; set; } = "";
    public string? TargetAudience { get; set; }
    public string? Tone { get; set; }
    public string? KeyPoints { get; set; }
    public string? CreatedBy { get; set; }
}

public class GeneratedTemplateResult
{
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public string PlainText { get; set; } = "";
    public List<string> Variables { get; set; } = new();
}
