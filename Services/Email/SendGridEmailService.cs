using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevApi.Services.Email;

/// <summary>
/// Email service using SendGrid API
/// Supports sender masking - send as different "From" addresses through one account
/// </summary>
public class SendGridEmailService : IEmailService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<SendGridEmailService> _logger;
    private readonly SendGridConfig _config;
    private const string BaseUrl = "https://api.sendgrid.com/v3/";

    public string ProviderType => "sendgrid";

    public SendGridEmailService(HttpClient httpClient, SendGridConfig config, ILogger<SendGridEmailService> logger)
    {
        _httpClient = httpClient;
        _config = config;
        _logger = logger;

        _httpClient.BaseAddress = new Uri(BaseUrl);
        _httpClient.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", config.ApiKey);
    }

    public async Task<EmailResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        try
        {
            var payload = BuildSendGridPayload(message);

            var response = await _httpClient.PostAsJsonAsync("mail/send", payload, cancellationToken);
            var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                // SendGrid returns message ID in X-Message-Id header
                string messageId;
                if (response.Headers.TryGetValues("X-Message-Id", out var values))
                {
                    messageId = values.FirstOrDefault() ?? Guid.NewGuid().ToString();
                }
                else
                {
                    messageId = Guid.NewGuid().ToString();
                }

                _logger.LogInformation("Email sent via SendGrid: {MessageId} to {To}",
                    messageId, message.To.FirstOrDefault()?.Email);

                return EmailResult.Succeeded(messageId);
            }
            else
            {
                _logger.LogError("SendGrid error: {StatusCode} - {Content}",
                    response.StatusCode, responseContent);
                return EmailResult.Failed($"HTTP {(int)response.StatusCode}: {responseContent}");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SendGrid exception sending email");
            return EmailResult.Failed(ex.Message);
        }
    }

    public async Task<EmailResult> SendTemplateAsync(string templateId, EmailMessage message,
        Dictionary<string, string> variables, CancellationToken cancellationToken = default)
    {
        try
        {
            var payload = BuildSendGridPayload(message);
            payload.TemplateId = templateId;

            // Add dynamic template data
            if (payload.Personalizations?.Count > 0)
            {
                payload.Personalizations[0].DynamicTemplateData = variables;
            }

            var response = await _httpClient.PostAsJsonAsync("mail/send", payload, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                string messageId;
                if (response.Headers.TryGetValues("X-Message-Id", out var values))
                {
                    messageId = values.FirstOrDefault() ?? Guid.NewGuid().ToString();
                }
                else
                {
                    messageId = Guid.NewGuid().ToString();
                }

                return EmailResult.Succeeded(messageId);
            }
            else
            {
                var error = await response.Content.ReadAsStringAsync(cancellationToken);
                return EmailResult.Failed(error);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SendGrid template email exception");
            return EmailResult.Failed(ex.Message);
        }
    }

    public async Task<List<EmailResult>> SendBulkAsync(List<EmailMessage> messages,
        CancellationToken cancellationToken = default)
    {
        var results = new List<EmailResult>();

        // SendGrid supports batch sending, but for simplicity we'll send individually
        // with rate limiting
        foreach (var message in messages)
        {
            var result = await SendAsync(message, cancellationToken);
            results.Add(result);

            // Small delay to respect rate limits
            await Task.Delay(100, cancellationToken);
        }

        return results;
    }

    public async Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            // Check API key by listing sender identities
            var response = await _httpClient.GetAsync("verified_senders", cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private SendGridPayload BuildSendGridPayload(EmailMessage message)
    {
        // Sanitize all inputs to prevent header injection and XSS
        var sanitizedFromEmail = EmailSanitizer.SanitizeEmail(message.From.Email);
        var sanitizedFromName = EmailSanitizer.SanitizeName(message.From.Name);
        var sanitizedSubject = EmailSanitizer.SanitizeSubject(message.Subject);

        var payload = new SendGridPayload
        {
            From = new SendGridEmail
            {
                Email = sanitizedFromEmail,
                Name = sanitizedFromName
            },
            Personalizations = new List<SendGridPersonalization>
            {
                new()
                {
                    To = message.To
                        .Select(t => new SendGridEmail
                        {
                            Email = EmailSanitizer.SanitizeEmail(t.Email),
                            Name = EmailSanitizer.SanitizeName(t.Name)
                        })
                        .Where(e => !string.IsNullOrEmpty(e.Email))
                        .ToList(),
                    Cc = message.Cc.Any()
                        ? message.Cc
                            .Select(c => new SendGridEmail
                            {
                                Email = EmailSanitizer.SanitizeEmail(c.Email),
                                Name = EmailSanitizer.SanitizeName(c.Name)
                            })
                            .Where(e => !string.IsNullOrEmpty(e.Email))
                            .ToList()
                        : null,
                    Bcc = message.Bcc.Any()
                        ? message.Bcc
                            .Select(b => new SendGridEmail
                            {
                                Email = EmailSanitizer.SanitizeEmail(b.Email),
                                Name = EmailSanitizer.SanitizeName(b.Name)
                            })
                            .Where(e => !string.IsNullOrEmpty(e.Email))
                            .ToList()
                        : null
                }
            },
            Subject = sanitizedSubject,
            TrackingSettings = new SendGridTrackingSettings
            {
                OpenTracking = new SendGridTracking { Enable = message.TrackOpens },
                ClickTracking = new SendGridTracking { Enable = message.TrackClicks }
            }
        };

        // Reply-To for masking - this is where replies go
        if (message.ReplyTo != null)
        {
            var sanitizedReplyToEmail = EmailSanitizer.SanitizeEmail(message.ReplyTo.Email);
            if (!string.IsNullOrEmpty(sanitizedReplyToEmail))
            {
                payload.ReplyTo = new SendGridEmail
                {
                    Email = sanitizedReplyToEmail,
                    Name = EmailSanitizer.SanitizeName(message.ReplyTo.Name)
                };
            }
        }
        else if (!string.IsNullOrEmpty(_config.DefaultReplyTo))
        {
            var sanitizedDefault = EmailSanitizer.SanitizeEmail(_config.DefaultReplyTo);
            if (!string.IsNullOrEmpty(sanitizedDefault))
            {
                payload.ReplyTo = new SendGridEmail { Email = sanitizedDefault };
            }
        }

        // Content with HTML sanitization
        payload.Content = new List<SendGridContent>();

        if (!string.IsNullOrEmpty(message.TextBody))
        {
            payload.Content.Add(new SendGridContent { Type = "text/plain", Value = message.TextBody });
        }

        if (!string.IsNullOrEmpty(message.HtmlBody))
        {
            // Sanitize HTML to prevent XSS
            var sanitizedHtml = EmailSanitizer.SanitizeHtml(message.HtmlBody);
            payload.Content.Add(new SendGridContent { Type = "text/html", Value = sanitizedHtml });
        }

        // Custom headers for tracking with sanitization
        payload.Headers = new Dictionary<string, string>();

        if (!string.IsNullOrEmpty(message.LeadId))
            payload.Headers["X-Lead-Id"] = EmailSanitizer.SanitizeHeader(message.LeadId);
        if (!string.IsNullOrEmpty(message.CampaignId))
            payload.Headers["X-Campaign-Id"] = EmailSanitizer.SanitizeHeader(message.CampaignId);
        if (!string.IsNullOrEmpty(message.PersonaId))
            payload.Headers["X-Persona-Id"] = EmailSanitizer.SanitizeHeader(message.PersonaId);

        foreach (var header in message.Headers)
        {
            var sanitizedKey = EmailSanitizer.SanitizeHeaderKey(header.Key);
            var sanitizedValue = EmailSanitizer.SanitizeHeader(header.Value);
            if (!string.IsNullOrEmpty(sanitizedKey) && !string.IsNullOrEmpty(sanitizedValue))
                payload.Headers[sanitizedKey] = sanitizedValue;
        }

        // Custom args for webhook callbacks (sanitize to prevent injection)
        payload.CustomArgs = new Dictionary<string, string>
        {
            ["lead_id"] = EmailSanitizer.SanitizeHeader(message.LeadId ?? ""),
            ["campaign_id"] = EmailSanitizer.SanitizeHeader(message.CampaignId ?? ""),
            ["persona_id"] = EmailSanitizer.SanitizeHeader(message.PersonaId ?? "")
        };

        // Attachments
        if (message.Attachments.Any())
        {
            payload.Attachments = message.Attachments.Select(a => new SendGridAttachment
            {
                Filename = a.Filename,
                Type = a.ContentType,
                Content = Convert.ToBase64String(a.Content),
                Disposition = a.Inline ? "inline" : "attachment",
                ContentId = a.ContentId
            }).ToList();
        }

        return payload;
    }
}

#region SendGrid API Models

public class SendGridConfig
{
    public string ApiKey { get; set; } = "";
    public string? DefaultReplyTo { get; set; }
    public string? DefaultFromEmail { get; set; }
    public string? DefaultFromName { get; set; }
    public string? WebhookUrl { get; set; }
}

internal class SendGridPayload
{
    [JsonPropertyName("personalizations")]
    public List<SendGridPersonalization>? Personalizations { get; set; }

    [JsonPropertyName("from")]
    public SendGridEmail? From { get; set; }

    [JsonPropertyName("reply_to")]
    public SendGridEmail? ReplyTo { get; set; }

    [JsonPropertyName("subject")]
    public string? Subject { get; set; }

    [JsonPropertyName("content")]
    public List<SendGridContent>? Content { get; set; }

    [JsonPropertyName("attachments")]
    public List<SendGridAttachment>? Attachments { get; set; }

    [JsonPropertyName("template_id")]
    public string? TemplateId { get; set; }

    [JsonPropertyName("headers")]
    public Dictionary<string, string>? Headers { get; set; }

    [JsonPropertyName("custom_args")]
    public Dictionary<string, string>? CustomArgs { get; set; }

    [JsonPropertyName("tracking_settings")]
    public SendGridTrackingSettings? TrackingSettings { get; set; }
}

internal class SendGridPersonalization
{
    [JsonPropertyName("to")]
    public List<SendGridEmail>? To { get; set; }

    [JsonPropertyName("cc")]
    public List<SendGridEmail>? Cc { get; set; }

    [JsonPropertyName("bcc")]
    public List<SendGridEmail>? Bcc { get; set; }

    [JsonPropertyName("dynamic_template_data")]
    public Dictionary<string, string>? DynamicTemplateData { get; set; }
}

internal class SendGridEmail
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = "";

    [JsonPropertyName("name")]
    public string? Name { get; set; }
}

internal class SendGridContent
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("value")]
    public string Value { get; set; } = "";
}

internal class SendGridAttachment
{
    [JsonPropertyName("filename")]
    public string Filename { get; set; } = "";

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("content")]
    public string Content { get; set; } = "";

    [JsonPropertyName("disposition")]
    public string? Disposition { get; set; }

    [JsonPropertyName("content_id")]
    public string? ContentId { get; set; }
}

internal class SendGridTrackingSettings
{
    [JsonPropertyName("open_tracking")]
    public SendGridTracking? OpenTracking { get; set; }

    [JsonPropertyName("click_tracking")]
    public SendGridTracking? ClickTracking { get; set; }
}

internal class SendGridTracking
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; }
}

#endregion
