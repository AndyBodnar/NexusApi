using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using DevApi.Services;
using DevApi.Models;

namespace DevApi.Controllers;

[ApiController]
[Route("api/email-templates")]
[Authorize]
public class EmailTemplatesController : ControllerBase
{
    private readonly IEmailTemplateService _templateService;
    private readonly ILogger<EmailTemplatesController> _logger;

    public EmailTemplatesController(
        IEmailTemplateService templateService,
        ILogger<EmailTemplatesController> logger)
    {
        _templateService = templateService;
        _logger = logger;
    }

    /// <summary>
    /// Get all email templates for an app
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<List<EmailTemplate>>> GetTemplates(
        [FromQuery] string appId,
        [FromQuery] string? category = null)
    {
        if (string.IsNullOrEmpty(appId))
        {
            return BadRequest(new { error = "appId is required" });
        }

        var templates = await _templateService.GetTemplatesAsync(appId, category);
        return templates;
    }

    /// <summary>
    /// Get a single email template by ID
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<EmailTemplate>> GetTemplate(string id)
    {
        var template = await _templateService.GetTemplateAsync(id);
        if (template == null)
        {
            return NotFound(new { error = "Template not found" });
        }
        return template;
    }

    /// <summary>
    /// Create a new email template
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<EmailTemplate>> CreateTemplate([FromBody] CreateTemplateRequest request)
    {
        if (string.IsNullOrEmpty(request.AppId))
        {
            return BadRequest(new { error = "appId is required" });
        }

        if (string.IsNullOrEmpty(request.Name))
        {
            return BadRequest(new { error = "name is required" });
        }

        var template = await _templateService.CreateTemplateAsync(request);
        return CreatedAtAction(nameof(GetTemplate), new { id = template.Id }, template);
    }

    /// <summary>
    /// Update an existing email template
    /// </summary>
    [HttpPut("{id}")]
    public async Task<ActionResult<EmailTemplate>> UpdateTemplate(string id, [FromBody] UpdateTemplateRequest request)
    {
        var template = await _templateService.UpdateTemplateAsync(id, request);
        if (template == null)
        {
            return NotFound(new { error = "Template not found" });
        }
        return template;
    }

    /// <summary>
    /// Delete an email template
    /// </summary>
    [HttpDelete("{id}")]
    public async Task<ActionResult> DeleteTemplate(string id)
    {
        var success = await _templateService.DeleteTemplateAsync(id);
        if (!success)
        {
            return NotFound(new { error = "Template not found" });
        }
        return NoContent();
    }

    /// <summary>
    /// Generate an email template using AI
    /// </summary>
    [HttpPost("generate")]
    public async Task<ActionResult<EmailTemplate>> GenerateTemplate([FromBody] GenerateTemplateRequest request)
    {
        if (string.IsNullOrEmpty(request.AppId))
        {
            return BadRequest(new { error = "appId is required" });
        }

        if (string.IsNullOrEmpty(request.Purpose))
        {
            return BadRequest(new { error = "purpose is required" });
        }

        try
        {
            var template = await _templateService.GenerateTemplateAsync(request);
            return CreatedAtAction(nameof(GetTemplate), new { id = template.Id }, template);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to generate email template");
            return StatusCode(500, new { error = "Failed to generate template", details = ex.Message });
        }
    }

    /// <summary>
    /// Preview a template with variable substitution
    /// </summary>
    [HttpPost("{id}/preview")]
    public async Task<ActionResult<TemplatePreviewResponse>> PreviewTemplate(
        string id,
        [FromBody] Dictionary<string, string> variables)
    {
        try
        {
            var preview = await _templateService.PreviewTemplateAsync(id, variables);
            return new TemplatePreviewResponse { Html = preview };
        }
        catch (ArgumentException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    /// <summary>
    /// Clone an existing template
    /// </summary>
    [HttpPost("{id}/clone")]
    public async Task<ActionResult<EmailTemplate>> CloneTemplate(string id, [FromBody] CloneTemplateRequest request)
    {
        if (string.IsNullOrEmpty(request.NewName))
        {
            return BadRequest(new { error = "newName is required" });
        }

        var template = await _templateService.CloneTemplateAsync(id, request.NewName);
        if (template == null)
        {
            return NotFound(new { error = "Template not found" });
        }
        return CreatedAtAction(nameof(GetTemplate), new { id = template.Id }, template);
    }

    /// <summary>
    /// Get templates by category
    /// </summary>
    [HttpGet("categories")]
    public ActionResult<List<TemplateCategoryInfo>> GetCategories()
    {
        return new List<TemplateCategoryInfo>
        {
            new() { Key = "cold_outreach", Name = "Cold Outreach", Description = "Initial contact with new prospects" },
            new() { Key = "follow_up", Name = "Follow Up", Description = "Follow-up emails after initial contact" },
            new() { Key = "meeting_request", Name = "Meeting Request", Description = "Request for meetings or demos" },
            new() { Key = "partnership", Name = "Partnership", Description = "Partnership and collaboration proposals" },
            new() { Key = "custom", Name = "Custom", Description = "Custom templates for specific use cases" }
        };
    }
}

// DTOs
public class TemplatePreviewResponse
{
    public string Html { get; set; } = "";
}

public class CloneTemplateRequest
{
    public string NewName { get; set; } = "";
}

public class TemplateCategoryInfo
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
}
