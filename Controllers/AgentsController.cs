using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using DevApi.Data;
using DevApi.DTOs;
using DevApi.Models;
using DevApi.Services.Security;

namespace DevApi.Controllers;

[ApiController]
[Route("api/agents")]
[Authorize]
public class AgentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IEncryptionService _encryption;

    public AgentsController(AppDbContext db, IEncryptionService encryption)
    {
        _db = db;
        _encryption = encryption;
    }

    private string? GetAppId() => User.FindFirst("appId")?.Value;

    /// <summary>
    /// Verifies that the campaign belongs to the current user's app
    /// </summary>
    private async Task<AgentCampaign?> GetCampaignWithOwnershipCheck(string campaignId)
    {
        var campaign = await _db.Campaigns.FindAsync(campaignId);
        if (campaign == null) return null;

        var appId = GetAppId();
        // Super admins (no appId) can access any campaign
        if (appId != null && campaign.AppId != appId) return null;

        return campaign;
    }

    /// <summary>
    /// Verifies that the lead's campaign belongs to the current user's app
    /// </summary>
    private async Task<AgentLead?> GetLeadWithOwnershipCheck(string leadId)
    {
        var lead = await _db.Leads.Include(l => l.Campaign).FirstOrDefaultAsync(l => l.Id == leadId);
        if (lead == null) return null;

        var appId = GetAppId();
        // Super admins (no appId) can access any lead
        if (appId != null && lead.Campaign?.AppId != appId) return null;

        return lead;
    }

    /// <summary>
    /// Verifies that the email account belongs to the current user's app
    /// </summary>
    private async Task<EmailAccount?> GetEmailAccountWithOwnershipCheck(string accountId)
    {
        var account = await _db.EmailAccounts.FindAsync(accountId);
        if (account == null) return null;

        var appId = GetAppId();
        // Super admins (no appId) can access any account
        if (appId != null && account.AppId != appId) return null;

        return account;
    }

    /// <summary>
    /// Get agent dashboard statistics
    /// </summary>
    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard()
    {
        var appId = GetAppId();

        var campaignsQuery = _db.Campaigns.AsNoTracking().AsQueryable();
        if (appId != null)
            campaignsQuery = campaignsQuery.Where(c => c.AppId == appId);

        var campaigns = await campaignsQuery.ToListAsync();
        var campaignIds = campaigns.Select(c => c.Id).ToList();

        var leads = await _db.Leads
            .AsNoTracking()
            .Where(l => campaignIds.Contains(l.CampaignId))
            .ToListAsync();

        var totalCampaigns = campaigns.Count;
        var activeCampaigns = campaigns.Count(c => c.Status == "active");
        var totalLeads = leads.Count;
        var qualifiedLeads = leads.Count(l => l.Status == "qualified");
        var convertedLeads = leads.Count(l => l.Status == "converted");
        var totalEmailsSent = leads.Sum(l => l.EmailsSent);
        var totalReplies = leads.Sum(l => l.Replies);
        var replyRate = totalEmailsSent > 0 ? (double)totalReplies / totalEmailsSent * 100 : 0;
        var conversionRate = totalLeads > 0 ? (double)convertedLeads / totalLeads * 100 : 0;

        var topCampaigns = campaigns
            .OrderByDescending(c => c.ConvertedLeads)
            .Take(5)
            .Select(c => new CampaignPerformance(
                c.Id,
                c.Name,
                c.TotalLeads,
                c.ConvertedLeads,
                c.TotalLeads > 0 ? (double)c.ConvertedLeads / c.TotalLeads * 100 : 0
            ))
            .ToList();

        var leadsByStatus = leads
            .GroupBy(l => l.Status)
            .Select(g => new LeadStatusCount(g.Key, g.Count()))
            .ToList();

        return Ok(new AgentDashboardStats(
            totalCampaigns,
            activeCampaigns,
            totalLeads,
            qualifiedLeads,
            convertedLeads,
            totalEmailsSent,
            totalReplies,
            Math.Round(replyRate, 2),
            Math.Round(conversionRate, 2),
            topCampaigns,
            leadsByStatus
        ));
    }

    #region Campaigns

    /// <summary>
    /// List all campaigns
    /// </summary>
    [HttpGet("campaigns")]
    public async Task<IActionResult> GetCampaigns([FromQuery] string? status = null)
    {
        var appId = GetAppId();
        var query = _db.Campaigns.AsNoTracking().AsQueryable();

        if (appId != null)
            query = query.Where(c => c.AppId == appId);
        if (!string.IsNullOrEmpty(status))
            query = query.Where(c => c.Status == status);

        var campaigns = await query
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new CampaignSummary(
                c.Id,
                c.Name,
                c.Description,
                c.Status,
                c.Type,
                c.TotalLeads,
                c.ContactedLeads,
                c.ConvertedLeads,
                c.RepliedLeads,
                c.CreatedAt,
                c.StartedAt
            ))
            .ToListAsync();

        return Ok(campaigns);
    }

    /// <summary>
    /// Get single campaign
    /// </summary>
    [HttpGet("campaigns/{id}")]
    public async Task<IActionResult> GetCampaign(string id)
    {
        var campaign = await GetCampaignWithOwnershipCheck(id);
        if (campaign == null) return NotFound();

        return Ok(new CampaignSummary(
            campaign.Id,
            campaign.Name,
            campaign.Description,
            campaign.Status,
            campaign.Type,
            campaign.TotalLeads,
            campaign.ContactedLeads,
            campaign.ConvertedLeads,
            campaign.RepliedLeads,
            campaign.CreatedAt,
            campaign.StartedAt
        ));
    }

    /// <summary>
    /// Create campaign
    /// </summary>
    [HttpPost("campaigns")]
    public async Task<IActionResult> CreateCampaign([FromBody] CreateCampaignRequest request)
    {
        var appId = GetAppId();
        if (appId == null)
            return BadRequest(new { error = "App context required" });

        var campaign = new AgentCampaign
        {
            AppId = appId,
            Name = request.Name,
            Description = request.Description,
            Type = request.Type,
            Status = "draft"
        };

        _db.Campaigns.Add(campaign);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetCampaign), new { id = campaign.Id }, new CampaignSummary(
            campaign.Id,
            campaign.Name,
            campaign.Description,
            campaign.Status,
            campaign.Type,
            campaign.TotalLeads,
            campaign.ContactedLeads,
            campaign.ConvertedLeads,
            campaign.RepliedLeads,
            campaign.CreatedAt,
            campaign.StartedAt
        ));
    }

    /// <summary>
    /// Update campaign
    /// </summary>
    [HttpPut("campaigns/{id}")]
    public async Task<IActionResult> UpdateCampaign(string id, [FromBody] UpdateCampaignRequest request)
    {
        var campaign = await GetCampaignWithOwnershipCheck(id);
        if (campaign == null) return NotFound();

        if (request.Name != null) campaign.Name = request.Name;
        if (request.Description != null) campaign.Description = request.Description;
        if (request.Type != null) campaign.Type = request.Type;
        if (request.Status != null)
        {
            var oldStatus = campaign.Status;
            campaign.Status = request.Status;
            if (oldStatus != "active" && request.Status == "active")
                campaign.StartedAt = DateTime.UtcNow;
        }
        campaign.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return Ok(new CampaignSummary(
            campaign.Id,
            campaign.Name,
            campaign.Description,
            campaign.Status,
            campaign.Type,
            campaign.TotalLeads,
            campaign.ContactedLeads,
            campaign.ConvertedLeads,
            campaign.RepliedLeads,
            campaign.CreatedAt,
            campaign.StartedAt
        ));
    }

    /// <summary>
    /// Delete campaign
    /// </summary>
    [HttpDelete("campaigns/{id}")]
    public async Task<IActionResult> DeleteCampaign(string id)
    {
        var campaign = await GetCampaignWithOwnershipCheck(id);
        if (campaign == null) return NotFound();

        _db.Campaigns.Remove(campaign);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    #endregion

    #region Leads

    /// <summary>
    /// List leads (optionally filtered by campaign)
    /// </summary>
    [HttpGet("leads")]
    public async Task<IActionResult> GetLeads(
        [FromQuery] string? campaignId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int limit = 50)
    {
        var appId = GetAppId();
        var query = _db.Leads
            .AsNoTracking()
            .Include(l => l.Persona)
            .AsQueryable();

        if (appId != null)
        {
            var campaignIds = await _db.Campaigns
                .AsNoTracking()
                .Where(c => c.AppId == appId)
                .Select(c => c.Id)
                .ToListAsync();
            query = query.Where(l => campaignIds.Contains(l.CampaignId));
        }

        if (!string.IsNullOrEmpty(campaignId))
            query = query.Where(l => l.CampaignId == campaignId);
        if (!string.IsNullOrEmpty(status))
            query = query.Where(l => l.Status == status);
        if (!string.IsNullOrEmpty(search))
            query = query.Where(l =>
                (l.FirstName != null && l.FirstName.Contains(search)) ||
                (l.LastName != null && l.LastName.Contains(search)) ||
                l.Email.Contains(search) ||
                (l.Company != null && l.Company.Contains(search)));

        var total = await query.CountAsync();
        var leads = await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * limit)
            .Take(limit)
            .Select(l => new LeadSummary(
                l.Id,
                l.CampaignId,
                l.PersonaId,
                l.FirstName,
                l.LastName,
                l.Email,
                l.Phone,
                l.Company,
                l.Title,
                l.Location,
                l.LinkedInUrl,
                l.Status,
                l.Score,
                l.Source,
                l.EmailsSent,
                l.EmailsOpened,
                l.Replies,
                l.LastContactedAt,
                l.LastRepliedAt,
                l.Notes,
                l.Tags,
                l.CreatedAt,
                l.Persona != null ? new PersonaSummary(
                    l.Persona.Id,
                    l.Persona.TeamId,
                    l.Persona.Name,
                    l.Persona.FirstName,
                    l.Persona.LastName,
                    l.Persona.Email,
                    l.Persona.Title,
                    l.Persona.Role,
                    l.Persona.Tone,
                    l.Persona.TotalInteractions,
                    l.Persona.SuccessfulInteractions,
                    l.Persona.CreatedAt
                ) : null
            ))
            .ToListAsync();

        return Ok(new { leads, total, page, limit });
    }

    /// <summary>
    /// Get single lead
    /// </summary>
    [HttpGet("leads/{id}")]
    public async Task<IActionResult> GetLead(string id)
    {
        var lead = await GetLeadWithOwnershipCheck(id);
        if (lead == null) return NotFound();

        // Load persona for response
        await _db.Entry(lead).Reference(l => l.Persona).LoadAsync();

        return Ok(new LeadSummary(
            lead.Id,
            lead.CampaignId,
            lead.PersonaId,
            lead.FirstName,
            lead.LastName,
            lead.Email,
            lead.Phone,
            lead.Company,
            lead.Title,
            lead.Location,
            lead.LinkedInUrl,
            lead.Status,
            lead.Score,
            lead.Source,
            lead.EmailsSent,
            lead.EmailsOpened,
            lead.Replies,
            lead.LastContactedAt,
            lead.LastRepliedAt,
            lead.Notes,
            lead.Tags,
            lead.CreatedAt,
            lead.Persona != null ? new PersonaSummary(
                lead.Persona.Id,
                lead.Persona.TeamId,
                lead.Persona.Name,
                lead.Persona.FirstName,
                lead.Persona.LastName,
                lead.Persona.Email,
                lead.Persona.Title,
                lead.Persona.Role,
                lead.Persona.Tone,
                lead.Persona.TotalInteractions,
                lead.Persona.SuccessfulInteractions,
                lead.Persona.CreatedAt
            ) : null
        ));
    }

    /// <summary>
    /// Create lead
    /// </summary>
    [HttpPost("leads")]
    public async Task<IActionResult> CreateLead([FromBody] CreateLeadRequest request)
    {
        var campaign = await _db.Campaigns.FindAsync(request.CampaignId);
        if (campaign == null)
            return BadRequest(new { error = "Campaign not found" });

        var lead = new AgentLead
        {
            CampaignId = request.CampaignId,
            PersonaId = request.PersonaId,
            FirstName = request.FirstName,
            LastName = request.LastName,
            Email = request.Email,
            Phone = request.Phone,
            Company = request.Company,
            Title = request.Title,
            Location = request.Location,
            LinkedInUrl = request.LinkedInUrl,
            Source = request.Source ?? "manual",
            Notes = request.Notes,
            Tags = request.Tags,
            Status = "new"
        };

        _db.Leads.Add(lead);
        campaign.TotalLeads++;
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetLead), new { id = lead.Id }, lead);
    }

    /// <summary>
    /// Update lead
    /// </summary>
    [HttpPut("leads/{id}")]
    public async Task<IActionResult> UpdateLead(string id, [FromBody] UpdateLeadRequest request)
    {
        var lead = await GetLeadWithOwnershipCheck(id);
        if (lead == null) return NotFound();

        if (request.PersonaId != null) lead.PersonaId = request.PersonaId;
        if (request.FirstName != null) lead.FirstName = request.FirstName;
        if (request.LastName != null) lead.LastName = request.LastName;
        if (request.Email != null) lead.Email = request.Email;
        if (request.Phone != null) lead.Phone = request.Phone;
        if (request.Company != null) lead.Company = request.Company;
        if (request.Title != null) lead.Title = request.Title;
        if (request.Location != null) lead.Location = request.Location;
        if (request.LinkedInUrl != null) lead.LinkedInUrl = request.LinkedInUrl;
        if (request.Status != null) lead.Status = request.Status;
        if (request.Score.HasValue) lead.Score = request.Score.Value;
        if (request.Notes != null) lead.Notes = request.Notes;
        if (request.Tags != null) lead.Tags = request.Tags;
        lead.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return Ok(lead);
    }

    /// <summary>
    /// Delete lead
    /// </summary>
    [HttpDelete("leads/{id}")]
    public async Task<IActionResult> DeleteLead(string id)
    {
        var lead = await GetLeadWithOwnershipCheck(id);
        if (lead == null) return NotFound();

        var campaign = await _db.Campaigns.FindAsync(lead.CampaignId);
        if (campaign != null)
            campaign.TotalLeads--;

        _db.Leads.Remove(lead);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Bulk import leads
    /// </summary>
    [HttpPost("leads/bulk")]
    public async Task<IActionResult> BulkImportLeads([FromBody] BulkLeadImportRequest request)
    {
        var campaign = await _db.Campaigns.FindAsync(request.CampaignId);
        if (campaign == null)
            return BadRequest(new { error = "Campaign not found" });

        var leads = request.Leads.Select(r => new AgentLead
        {
            CampaignId = request.CampaignId,
            PersonaId = r.PersonaId,
            FirstName = r.FirstName,
            LastName = r.LastName,
            Email = r.Email,
            Phone = r.Phone,
            Company = r.Company,
            Title = r.Title,
            Location = r.Location,
            LinkedInUrl = r.LinkedInUrl,
            Source = r.Source ?? "import",
            Notes = r.Notes,
            Tags = r.Tags,
            Status = "new"
        }).ToList();

        _db.Leads.AddRange(leads);
        campaign.TotalLeads += leads.Count;
        await _db.SaveChangesAsync();

        return Ok(new { imported = leads.Count });
    }

    #endregion

    #region Email Accounts

    /// <summary>
    /// List email accounts
    /// </summary>
    [HttpGet("email-accounts")]
    public async Task<IActionResult> GetEmailAccounts()
    {
        var appId = GetAppId();
        var query = _db.EmailAccounts.AsNoTracking().AsQueryable();

        if (appId != null)
            query = query.Where(e => e.AppId == appId);

        var accounts = await query
            .OrderBy(e => e.Email)
            .Select(e => new EmailAccountSummary(
                e.Id,
                e.Email,
                e.Name,
                e.Provider,
                e.Status,
                e.IsVerified,
                e.DailyLimit,
                e.WarmupDaysCompleted,
                e.TotalSent,
                e.TotalDelivered,
                e.TotalOpened,
                e.TotalClicked,
                e.TotalReplied,
                e.TotalBounced,
                e.CreatedAt
            ))
            .ToListAsync();

        return Ok(accounts);
    }

    /// <summary>
    /// Get single email account
    /// </summary>
    [HttpGet("email-accounts/{id}")]
    public async Task<IActionResult> GetEmailAccount(string id)
    {
        var account = await GetEmailAccountWithOwnershipCheck(id);
        if (account == null) return NotFound();

        return Ok(new EmailAccountSummary(
            account.Id,
            account.Email,
            account.Name,
            account.Provider,
            account.Status,
            account.IsVerified,
            account.DailyLimit,
            account.WarmupDaysCompleted,
            account.TotalSent,
            account.TotalDelivered,
            account.TotalOpened,
            account.TotalClicked,
            account.TotalReplied,
            account.TotalBounced,
            account.CreatedAt
        ));
    }

    /// <summary>
    /// Create email account
    /// </summary>
    [HttpPost("email-accounts")]
    public async Task<IActionResult> CreateEmailAccount([FromBody] CreateEmailAccountRequest request)
    {
        var appId = GetAppId();
        if (appId == null)
            return BadRequest(new { error = "App context required" });

        var account = new EmailAccount
        {
            AppId = appId,
            Email = request.Email,
            Name = request.Name,
            Provider = request.Provider,
            SmtpHost = request.SmtpHost,
            SmtpPort = request.SmtpPort ?? 587,
            SmtpUsername = request.SmtpUsername,
            SmtpPassword = !string.IsNullOrEmpty(request.SmtpPassword) ? _encryption.Encrypt(request.SmtpPassword) : null,
            ImapHost = request.ImapHost,
            ImapPort = request.ImapPort ?? 993,
            ImapUsername = request.ImapUsername,
            ImapPassword = !string.IsNullOrEmpty(request.ImapPassword) ? _encryption.Encrypt(request.ImapPassword) : null,
            ApiKey = !string.IsNullOrEmpty(request.ApiKey) ? _encryption.Encrypt(request.ApiKey) : null,
            DailyLimit = request.DailyLimit,
            Status = "warming"
        };

        _db.EmailAccounts.Add(account);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetEmailAccount), new { id = account.Id }, new EmailAccountSummary(
            account.Id,
            account.Email,
            account.Name,
            account.Provider,
            account.Status,
            account.IsVerified,
            account.DailyLimit,
            account.WarmupDaysCompleted,
            account.TotalSent,
            account.TotalDelivered,
            account.TotalOpened,
            account.TotalClicked,
            account.TotalReplied,
            account.TotalBounced,
            account.CreatedAt
        ));
    }

    /// <summary>
    /// Update email account
    /// </summary>
    [HttpPut("email-accounts/{id}")]
    public async Task<IActionResult> UpdateEmailAccount(string id, [FromBody] UpdateEmailAccountRequest request)
    {
        var account = await GetEmailAccountWithOwnershipCheck(id);
        if (account == null) return NotFound();

        if (request.Name != null) account.Name = request.Name;
        if (request.Status != null) account.Status = request.Status;
        if (request.DailyLimit.HasValue) account.DailyLimit = request.DailyLimit.Value;
        if (request.SmtpHost != null) account.SmtpHost = request.SmtpHost;
        if (request.SmtpPort.HasValue) account.SmtpPort = request.SmtpPort.Value;
        if (request.SmtpUsername != null) account.SmtpUsername = request.SmtpUsername;
        if (request.SmtpPassword != null) account.SmtpPassword = _encryption.Encrypt(request.SmtpPassword);
        if (request.ImapHost != null) account.ImapHost = request.ImapHost;
        if (request.ImapPort.HasValue) account.ImapPort = request.ImapPort.Value;
        if (request.ImapUsername != null) account.ImapUsername = request.ImapUsername;
        if (request.ImapPassword != null) account.ImapPassword = _encryption.Encrypt(request.ImapPassword);
        if (request.ApiKey != null) account.ApiKey = _encryption.Encrypt(request.ApiKey);
        account.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return Ok(new EmailAccountSummary(
            account.Id,
            account.Email,
            account.Name,
            account.Provider,
            account.Status,
            account.IsVerified,
            account.DailyLimit,
            account.WarmupDaysCompleted,
            account.TotalSent,
            account.TotalDelivered,
            account.TotalOpened,
            account.TotalClicked,
            account.TotalReplied,
            account.TotalBounced,
            account.CreatedAt
        ));
    }

    /// <summary>
    /// Delete email account
    /// </summary>
    [HttpDelete("email-accounts/{id}")]
    public async Task<IActionResult> DeleteEmailAccount(string id)
    {
        var account = await GetEmailAccountWithOwnershipCheck(id);
        if (account == null) return NotFound();

        _db.EmailAccounts.Remove(account);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    #endregion
}
