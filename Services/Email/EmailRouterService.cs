using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.Models;
using DevApi.Services.Security;

namespace DevApi.Services.Email;

/// <summary>
/// Routes emails through the appropriate provider with automatic masking support
/// Agents appear to send from their own email but everything routes through one real account
/// </summary>
public class EmailRouterService
{
    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<EmailRouterService> _logger;
    private readonly NotificationService? _notifications;
    private readonly IEncryptionService _encryption;

    public EmailRouterService(
        AppDbContext db,
        IHttpClientFactory httpClientFactory,
        ILoggerFactory loggerFactory,
        ILogger<EmailRouterService> logger,
        IEncryptionService encryption,
        NotificationService? notifications = null)
    {
        _db = db;
        _httpClientFactory = httpClientFactory;
        _loggerFactory = loggerFactory;
        _logger = logger;
        _encryption = encryption;
        _notifications = notifications;
    }

    /// <summary>
    /// Send an email as an agent persona (masked sender)
    /// The email appears to come from the persona but routes through the configured email account
    /// </summary>
    public async Task<EmailResult> SendAsPersonaAsync(
        string appId,
        string personaId,
        string leadId,
        string campaignId,
        string toEmail,
        string toName,
        string subject,
        string htmlBody,
        string? textBody = null,
        CancellationToken cancellationToken = default)
    {
        // Get persona for "From" address
        var persona = await _db.Personas.FindAsync(new object?[] { personaId }, cancellationToken);
        if (persona == null)
        {
            return EmailResult.Failed($"Persona {personaId} not found");
        }

        // Get active email account for this app
        var emailAccount = await _db.EmailAccounts
            .Where(e => e.AppId == appId && e.Status == "active" && e.IsVerified)
            .OrderBy(e => e.TotalSent) // Use account with least usage for distribution
            .FirstOrDefaultAsync(cancellationToken);

        if (emailAccount == null)
        {
            return EmailResult.Failed("No active email account configured");
        }

        // Check daily limit
        var todaySent = await GetTodaySentCountAsync(emailAccount.Id, cancellationToken);
        if (todaySent >= emailAccount.DailyLimit)
        {
            _logger.LogWarning("Daily limit reached for email account {AccountId}", emailAccount.Id);
            return EmailResult.Failed("Daily sending limit reached");
        }

        // Build the masked email message
        var message = new EmailMessage
        {
            // FROM: Shows the persona's email (what recipient sees)
            From = new EmailAddress(persona.Email ?? $"{persona.Name.ToLower().Replace(" ", ".")}@agent.local", persona.Name),

            // REPLY-TO: The real email account (where replies go)
            ReplyTo = new EmailAddress(emailAccount.Email, emailAccount.Name),

            To = new List<EmailAddress> { new(toEmail, toName) },

            // BCC the real account to track all outgoing mail
            Bcc = new List<EmailAddress> { new(emailAccount.Email) },

            Subject = subject,
            HtmlBody = htmlBody,
            TextBody = textBody,

            // Tracking metadata
            LeadId = leadId,
            CampaignId = campaignId,
            PersonaId = personaId,

            TrackOpens = true,
            TrackClicks = true
        };

        // Create the appropriate email service based on provider
        var emailService = CreateEmailService(emailAccount);

        // Send the email
        var result = await emailService.SendAsync(message, cancellationToken);

        // Log the send attempt
        await LogEmailSendAsync(emailAccount.Id, personaId, leadId, campaignId, toEmail, subject, result, cancellationToken);

        // Update stats
        if (result.Success)
        {
            emailAccount.TotalSent++;
            await _db.SaveChangesAsync(cancellationToken);

            // Notify real-time listeners
            if (_notifications != null)
            {
                await _notifications.NotifyEmailSentAsync(appId, new
                {
                    messageId = result.MessageId,
                    to = toEmail,
                    subject,
                    personaId,
                    leadId,
                    campaignId,
                    sentAt = DateTime.UtcNow
                });
            }
        }

        return result;
    }

    /// <summary>
    /// Send a simple email (for system notifications, password resets, etc.)
    /// Uses the first available email account or falls back to SMTP
    /// </summary>
    public async Task<EmailResult> SendEmailAsync(EmailRequest request, CancellationToken cancellationToken = default)
    {
        // Get first available email account
        var emailAccount = await _db.EmailAccounts
            .Where(e => e.Status == "active" && e.IsVerified)
            .OrderBy(e => e.TotalSent)
            .FirstOrDefaultAsync(cancellationToken);

        if (emailAccount == null)
        {
            _logger.LogWarning("No email account configured, attempting to send anyway");
            // Fall back to a basic SMTP config from environment or just log
            return EmailResult.Failed("No email account configured");
        }

        var message = new EmailMessage
        {
            From = new EmailAddress(emailAccount.Email, emailAccount.Name),
            To = new List<EmailAddress> { new(request.To, request.ToName) },
            Subject = request.Subject,
            HtmlBody = request.Body,
            TextBody = request.TextBody
        };

        var emailService = CreateEmailService(emailAccount);
        var result = await emailService.SendAsync(message, cancellationToken);

        if (result.Success)
        {
            emailAccount.TotalSent++;
            await _db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    /// <summary>
    /// Send email using a specific email account (direct, no masking)
    /// </summary>
    public async Task<EmailResult> SendDirectAsync(
        string emailAccountId,
        EmailMessage message,
        CancellationToken cancellationToken = default)
    {
        var emailAccount = await _db.EmailAccounts.FindAsync(new object?[] { emailAccountId }, cancellationToken);
        if (emailAccount == null)
        {
            return EmailResult.Failed($"Email account {emailAccountId} not found");
        }

        var emailService = CreateEmailService(emailAccount);
        return await emailService.SendAsync(message, cancellationToken);
    }

    /// <summary>
    /// Send bulk emails with rate limiting and distribution across accounts
    /// </summary>
    public async Task<List<EmailResult>> SendBulkAsPersonaAsync(
        string appId,
        string personaId,
        string campaignId,
        List<(string leadId, string toEmail, string toName, string subject, string htmlBody)> emails,
        CancellationToken cancellationToken = default)
    {
        var results = new List<EmailResult>();

        foreach (var email in emails)
        {
            if (cancellationToken.IsCancellationRequested) break;

            var result = await SendAsPersonaAsync(
                appId, personaId, email.leadId, campaignId,
                email.toEmail, email.toName, email.subject, email.htmlBody,
                cancellationToken: cancellationToken);

            results.Add(result);

            // Rate limiting between sends
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }

        return results;
    }

    /// <summary>
    /// Get available email accounts for an app
    /// </summary>
    public async Task<List<EmailAccount>> GetEmailAccountsAsync(string appId, CancellationToken cancellationToken = default)
    {
        return await _db.EmailAccounts
            .AsNoTracking()
            .Where(e => e.AppId == appId)
            .OrderBy(e => e.Name)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Test email account connection
    /// </summary>
    public async Task<bool> TestEmailAccountAsync(string emailAccountId, CancellationToken cancellationToken = default)
    {
        var emailAccount = await _db.EmailAccounts.FindAsync(new object?[] { emailAccountId }, cancellationToken);
        if (emailAccount == null) return false;

        var emailService = CreateEmailService(emailAccount);
        return await emailService.TestConnectionAsync(cancellationToken);
    }

    /// <summary>
    /// Process inbound webhook events (opens, clicks, bounces, replies)
    /// </summary>
    public async Task ProcessWebhookEventAsync(string provider, string eventType, Dictionary<string, object> eventData)
    {
        _logger.LogInformation("Processing {Provider} webhook: {EventType}", provider, eventType);

        // Extract tracking data from headers or custom args
        var leadId = eventData.TryGetValue("lead_id", out var lid) ? lid?.ToString() : null;
        var campaignId = eventData.TryGetValue("campaign_id", out var cid) ? cid?.ToString() : null;

        if (string.IsNullOrEmpty(leadId)) return;

        var lead = await _db.Leads.FindAsync(leadId);
        if (lead == null) return;

        switch (eventType.ToLower())
        {
            case "open":
            case "opened":
                lead.EmailsOpened++;
                break;

            case "click":
            case "clicked":
                // Could track specific links clicked
                break;

            case "bounce":
            case "bounced":
                lead.Status = "bounced";
                break;

            case "reply":
            case "replied":
                lead.Replies++;
                lead.Status = "replied";
                break;

            case "unsubscribe":
                lead.Status = "unsubscribed";
                break;
        }

        lead.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        // Update email account stats
        var emailAccountId = eventData.TryGetValue("email_account_id", out var eaid) ? eaid?.ToString() : null;
        if (!string.IsNullOrEmpty(emailAccountId))
        {
            var account = await _db.EmailAccounts.FindAsync(emailAccountId);
            if (account != null)
            {
                switch (eventType.ToLower())
                {
                    case "delivered":
                        account.TotalDelivered++;
                        break;
                    case "open":
                    case "opened":
                        account.TotalOpened++;
                        break;
                    case "click":
                    case "clicked":
                        account.TotalClicked++;
                        break;
                    case "reply":
                    case "replied":
                        account.TotalReplied++;
                        break;
                    case "bounce":
                    case "bounced":
                        account.TotalBounced++;
                        break;
                }
                await _db.SaveChangesAsync();
            }
        }

        // Notify dashboard
        if (_notifications != null && !string.IsNullOrEmpty(lead.Campaign?.AppId))
        {
            await _notifications.NotifyEmailEventAsync(lead.Campaign.AppId, eventType, new
            {
                leadId,
                campaignId,
                eventType,
                timestamp = DateTime.UtcNow
            });
        }
    }

    private IEmailService CreateEmailService(EmailAccount account)
    {
        var provider = account.Provider?.ToLower() ?? "smtp";

        switch (provider)
        {
            case "sendgrid":
                // Decrypt API key - TryDecrypt handles both encrypted and legacy plaintext values
                _encryption.TryDecrypt(account.ApiKey ?? "", out var decryptedApiKey);
                var sendGridConfig = new SendGridConfig
                {
                    ApiKey = decryptedApiKey ?? "",
                    DefaultReplyTo = account.Email,
                    DefaultFromEmail = account.Email,
                    DefaultFromName = account.Name
                };
                return new SendGridEmailService(
                    _httpClientFactory.CreateClient(),
                    sendGridConfig,
                    _loggerFactory.CreateLogger<SendGridEmailService>());

            case "smtp":
            case "gmail":
            case "outlook":
            default:
                // Decrypt SMTP password - TryDecrypt handles both encrypted and legacy plaintext values
                _encryption.TryDecrypt(account.SmtpPassword ?? "", out var decryptedSmtpPassword);
                var smtpConfig = new SmtpConfig
                {
                    Host = account.SmtpHost ?? GetDefaultSmtpHost(provider),
                    Port = account.SmtpPort > 0 ? account.SmtpPort : GetDefaultSmtpPort(provider),
                    UseSsl = true,
                    Username = account.Email,
                    Password = decryptedSmtpPassword ?? "",
                    DefaultReplyTo = account.Email,
                    DefaultFromEmail = account.Email,
                    DefaultFromName = account.Name
                };
                return new SmtpEmailService(
                    smtpConfig,
                    _loggerFactory.CreateLogger<SmtpEmailService>());
        }
    }

    private async Task<int> GetTodaySentCountAsync(string emailAccountId, CancellationToken cancellationToken)
    {
        var today = DateTime.UtcNow.Date;
        return await _db.EmailLogs
            .Where(l => l.EmailAccountId == emailAccountId && l.SentAt >= today)
            .CountAsync(cancellationToken);
    }

    private async Task LogEmailSendAsync(
        string emailAccountId,
        string personaId,
        string leadId,
        string campaignId,
        string toEmail,
        string subject,
        EmailResult result,
        CancellationToken cancellationToken)
    {
        var log = new EmailLog
        {
            Id = Guid.NewGuid().ToString(),
            EmailAccountId = emailAccountId,
            PersonaId = personaId,
            LeadId = leadId,
            CampaignId = campaignId,
            ToEmail = toEmail,
            Subject = subject,
            Status = result.Success ? "sent" : "failed",
            MessageId = result.MessageId,
            Error = result.Error,
            SentAt = DateTime.UtcNow
        };

        _db.EmailLogs.Add(log);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private static string GetDefaultSmtpHost(string provider) => provider switch
    {
        "gmail" => "smtp.gmail.com",
        "outlook" => "smtp.office365.com",
        _ => "smtp.gmail.com"
    };

    private static int GetDefaultSmtpPort(string provider) => provider switch
    {
        "gmail" => 587,
        "outlook" => 587,
        _ => 587
    };
}
