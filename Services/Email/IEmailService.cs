namespace DevApi.Services.Email;

/// <summary>
/// Interface for email sending services
/// </summary>
public interface IEmailService
{
    /// <summary>
    /// Send an email with optional masking
    /// </summary>
    Task<EmailResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default);

    /// <summary>
    /// Send email using template
    /// </summary>
    Task<EmailResult> SendTemplateAsync(string templateId, EmailMessage message, Dictionary<string, string> variables, CancellationToken cancellationToken = default);

    /// <summary>
    /// Send bulk emails
    /// </summary>
    Task<List<EmailResult>> SendBulkAsync(List<EmailMessage> messages, CancellationToken cancellationToken = default);

    /// <summary>
    /// Test email configuration
    /// </summary>
    Task<bool> TestConnectionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Get provider type
    /// </summary>
    string ProviderType { get; }
}

/// <summary>
/// Email message to send
/// </summary>
public class EmailMessage
{
    /// <summary>
    /// The display name and email address to show as the sender
    /// This is the "masked" address that recipients see
    /// </summary>
    public EmailAddress From { get; set; } = new();

    /// <summary>
    /// The actual email address to receive replies
    /// If different from From, this creates the "masking" effect
    /// </summary>
    public EmailAddress? ReplyTo { get; set; }

    /// <summary>
    /// List of recipients
    /// </summary>
    public List<EmailAddress> To { get; set; } = new();

    /// <summary>
    /// CC recipients
    /// </summary>
    public List<EmailAddress> Cc { get; set; } = new();

    /// <summary>
    /// BCC recipients (hidden from other recipients)
    /// Use this to BCC your real email for reply tracking
    /// </summary>
    public List<EmailAddress> Bcc { get; set; } = new();

    /// <summary>
    /// Email subject
    /// </summary>
    public string Subject { get; set; } = "";

    /// <summary>
    /// Plain text body
    /// </summary>
    public string? TextBody { get; set; }

    /// <summary>
    /// HTML body
    /// </summary>
    public string? HtmlBody { get; set; }

    /// <summary>
    /// Custom headers
    /// </summary>
    public Dictionary<string, string> Headers { get; set; } = new();

    /// <summary>
    /// Attachments
    /// </summary>
    public List<EmailAttachment> Attachments { get; set; } = new();

    /// <summary>
    /// Metadata for tracking
    /// </summary>
    public Dictionary<string, string> Metadata { get; set; } = new();

    /// <summary>
    /// Track opens via pixel
    /// </summary>
    public bool TrackOpens { get; set; } = true;

    /// <summary>
    /// Track clicks by rewriting links
    /// </summary>
    public bool TrackClicks { get; set; } = true;

    /// <summary>
    /// Reference IDs for correlation
    /// </summary>
    public string? LeadId { get; set; }
    public string? CampaignId { get; set; }
    public string? PersonaId { get; set; }
}

/// <summary>
/// Email address with optional display name
/// </summary>
public class EmailAddress
{
    public string Email { get; set; } = "";
    public string? Name { get; set; }

    public EmailAddress() { }

    public EmailAddress(string email, string? name = null)
    {
        Email = email;
        Name = name;
    }

    public override string ToString() =>
        string.IsNullOrEmpty(Name) ? Email : $"{Name} <{Email}>";
}

/// <summary>
/// Email attachment
/// </summary>
public class EmailAttachment
{
    public string Filename { get; set; } = "";
    public string ContentType { get; set; } = "application/octet-stream";
    public byte[] Content { get; set; } = Array.Empty<byte>();
    public bool Inline { get; set; } = false;
    public string? ContentId { get; set; }
}

/// <summary>
/// Result of sending an email
/// </summary>
public class EmailResult
{
    public bool Success { get; set; }
    public string? MessageId { get; set; }
    public string? Error { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Provider-specific response data
    /// </summary>
    public Dictionary<string, object> ProviderData { get; set; } = new();

    public static EmailResult Succeeded(string messageId) => new() { Success = true, MessageId = messageId };
    public static EmailResult Failed(string error) => new() { Success = false, Error = error };
}

/// <summary>
/// Simple email request for basic system emails
/// </summary>
public class EmailRequest
{
    public string To { get; set; } = "";
    public string? ToName { get; set; }
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public string? TextBody { get; set; }
}
