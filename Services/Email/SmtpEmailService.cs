using System.Net;
using System.Net.Mail;

namespace DevApi.Services.Email;

/// <summary>
/// Email service using SMTP
/// Supports sender masking via From address and Reply-To headers
/// </summary>
public class SmtpEmailService : IEmailService
{
    private readonly ILogger<SmtpEmailService> _logger;
    private readonly SmtpConfig _config;

    public string ProviderType => "smtp";

    public SmtpEmailService(SmtpConfig config, ILogger<SmtpEmailService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task<EmailResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        try
        {
            using var client = CreateSmtpClient();
            using var mailMessage = BuildMailMessage(message);

            await client.SendMailAsync(mailMessage, cancellationToken);

            var messageId = Guid.NewGuid().ToString();
            _logger.LogInformation("Email sent via SMTP: {MessageId} to {To}",
                messageId, message.To.FirstOrDefault()?.Email);

            return EmailResult.Succeeded(messageId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SMTP exception sending email");
            return EmailResult.Failed(ex.Message);
        }
    }

    public async Task<EmailResult> SendTemplateAsync(string templateId, EmailMessage message,
        Dictionary<string, string> variables, CancellationToken cancellationToken = default)
    {
        // SMTP doesn't support templates directly, so we'd need to load from DB
        // For now, apply simple variable replacement to body
        if (!string.IsNullOrEmpty(message.HtmlBody))
        {
            foreach (var kvp in variables)
            {
                message.HtmlBody = message.HtmlBody.Replace($"{{{{{kvp.Key}}}}}", kvp.Value);
            }
        }

        if (!string.IsNullOrEmpty(message.TextBody))
        {
            foreach (var kvp in variables)
            {
                message.TextBody = message.TextBody.Replace($"{{{{{kvp.Key}}}}}", kvp.Value);
            }
        }

        return await SendAsync(message, cancellationToken);
    }

    public async Task<List<EmailResult>> SendBulkAsync(List<EmailMessage> messages,
        CancellationToken cancellationToken = default)
    {
        var results = new List<EmailResult>();

        foreach (var message in messages)
        {
            var result = await SendAsync(message, cancellationToken);
            results.Add(result);

            // Rate limiting
            await Task.Delay(200, cancellationToken);
        }

        return results;
    }

    public async Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var client = CreateSmtpClient();

            // Try to connect but don't send
            var testMessage = new MailMessage(_config.Username, _config.Username, "Test", "Test connection");

            // This will throw if connection fails
            // Note: This actually sends a test email - in production you'd want a better check
            await client.SendMailAsync(testMessage, cancellationToken);

            return true;
        }
        catch
        {
            return false;
        }
    }

    private SmtpClient CreateSmtpClient()
    {
        var client = new SmtpClient(_config.Host, _config.Port)
        {
            EnableSsl = _config.UseSsl,
            Credentials = new NetworkCredential(_config.Username, _config.Password),
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = _config.TimeoutMs
        };

        return client;
    }

    private MailMessage BuildMailMessage(EmailMessage message)
    {
        // Sanitize From address to prevent header injection
        var sanitizedFromEmail = EmailSanitizer.SanitizeEmail(message.From.Email);
        var sanitizedFromName = EmailSanitizer.SanitizeName(message.From.Name);
        var from = new MailAddress(sanitizedFromEmail, sanitizedFromName);

        // Sanitize subject to prevent header injection
        var sanitizedSubject = EmailSanitizer.SanitizeSubject(message.Subject);

        var mailMessage = new MailMessage
        {
            From = from,
            Subject = sanitizedSubject,
            IsBodyHtml = !string.IsNullOrEmpty(message.HtmlBody)
        };

        // Set body with HTML sanitization
        if (!string.IsNullOrEmpty(message.HtmlBody))
        {
            // Sanitize HTML to prevent XSS
            mailMessage.Body = EmailSanitizer.SanitizeHtml(message.HtmlBody);

            // Add plain text as alternate view
            if (!string.IsNullOrEmpty(message.TextBody))
            {
                var plainView = AlternateView.CreateAlternateViewFromString(
                    message.TextBody, null, "text/plain");
                mailMessage.AlternateViews.Add(plainView);
            }
        }
        else if (!string.IsNullOrEmpty(message.TextBody))
        {
            mailMessage.Body = message.TextBody;
            mailMessage.IsBodyHtml = false;
        }

        // Add recipients with sanitization
        foreach (var to in message.To)
        {
            var sanitizedEmail = EmailSanitizer.SanitizeEmail(to.Email);
            var sanitizedName = EmailSanitizer.SanitizeName(to.Name);
            if (!string.IsNullOrEmpty(sanitizedEmail))
                mailMessage.To.Add(new MailAddress(sanitizedEmail, sanitizedName));
        }

        foreach (var cc in message.Cc)
        {
            var sanitizedEmail = EmailSanitizer.SanitizeEmail(cc.Email);
            var sanitizedName = EmailSanitizer.SanitizeName(cc.Name);
            if (!string.IsNullOrEmpty(sanitizedEmail))
                mailMessage.CC.Add(new MailAddress(sanitizedEmail, sanitizedName));
        }

        foreach (var bcc in message.Bcc)
        {
            var sanitizedEmail = EmailSanitizer.SanitizeEmail(bcc.Email);
            var sanitizedName = EmailSanitizer.SanitizeName(bcc.Name);
            if (!string.IsNullOrEmpty(sanitizedEmail))
                mailMessage.Bcc.Add(new MailAddress(sanitizedEmail, sanitizedName));
        }

        // Reply-To - THIS IS THE KEY FOR MASKING
        // Set this to your real email so replies come to you
        if (message.ReplyTo != null)
        {
            var sanitizedReplyTo = EmailSanitizer.SanitizeEmail(message.ReplyTo.Email);
            var sanitizedReplyToName = EmailSanitizer.SanitizeName(message.ReplyTo.Name);
            if (!string.IsNullOrEmpty(sanitizedReplyTo))
                mailMessage.ReplyToList.Add(new MailAddress(sanitizedReplyTo, sanitizedReplyToName));
        }
        else if (!string.IsNullOrEmpty(_config.DefaultReplyTo))
        {
            var sanitizedDefault = EmailSanitizer.SanitizeEmail(_config.DefaultReplyTo);
            if (!string.IsNullOrEmpty(sanitizedDefault))
                mailMessage.ReplyToList.Add(new MailAddress(sanitizedDefault));
        }

        // Custom headers with sanitization to prevent header injection
        foreach (var header in message.Headers)
        {
            var sanitizedKey = EmailSanitizer.SanitizeHeaderKey(header.Key);
            var sanitizedValue = EmailSanitizer.SanitizeHeader(header.Value);
            if (!string.IsNullOrEmpty(sanitizedKey) && !string.IsNullOrEmpty(sanitizedValue))
                mailMessage.Headers.Add(sanitizedKey, sanitizedValue);
        }

        // Tracking headers with sanitization
        if (!string.IsNullOrEmpty(message.LeadId))
            mailMessage.Headers.Add("X-Lead-Id", EmailSanitizer.SanitizeHeader(message.LeadId));
        if (!string.IsNullOrEmpty(message.CampaignId))
            mailMessage.Headers.Add("X-Campaign-Id", EmailSanitizer.SanitizeHeader(message.CampaignId));
        if (!string.IsNullOrEmpty(message.PersonaId))
            mailMessage.Headers.Add("X-Persona-Id", EmailSanitizer.SanitizeHeader(message.PersonaId));

        // Attachments
        foreach (var attachment in message.Attachments)
        {
            var stream = new MemoryStream(attachment.Content);
            var mailAttachment = new Attachment(stream, attachment.Filename, attachment.ContentType);

            if (attachment.Inline && !string.IsNullOrEmpty(attachment.ContentId))
            {
                mailAttachment.ContentDisposition!.Inline = true;
                mailAttachment.ContentId = attachment.ContentId;
            }

            mailMessage.Attachments.Add(mailAttachment);
        }

        return mailMessage;
    }
}

public class SmtpConfig
{
    public string Host { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string? DefaultReplyTo { get; set; }
    public string? DefaultFromEmail { get; set; }
    public string? DefaultFromName { get; set; }
    public int TimeoutMs { get; set; } = 30000;
}
