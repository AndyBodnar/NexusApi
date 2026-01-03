using System.Text;
using System.Text.RegularExpressions;
using System.Web;

namespace DevApi.Services.Email;

/// <summary>
/// Email sanitization utilities to prevent XSS and header injection attacks
/// </summary>
public static partial class EmailSanitizer
{
    // Pattern to detect newlines in headers (header injection)
    private static readonly Regex HeaderInjectionPattern = HeaderInjectionRegex();

    // Pattern to detect potentially dangerous HTML/script content
    private static readonly Regex DangerousTagsPattern = DangerousTagsRegex();

    // Pattern to detect event handlers
    private static readonly Regex EventHandlerPattern = EventHandlerRegex();

    // Pattern to detect javascript: URLs
    private static readonly Regex JavascriptUrlPattern = JavascriptUrlRegex();

    /// <summary>
    /// Sanitize email header values to prevent header injection attacks
    /// Removes newlines, carriage returns, and null bytes
    /// </summary>
    public static string SanitizeHeader(string? headerValue)
    {
        if (string.IsNullOrEmpty(headerValue))
            return string.Empty;

        // Remove any characters that could be used for header injection
        var sanitized = HeaderInjectionPattern.Replace(headerValue, " ");

        // Trim whitespace and limit length
        return sanitized.Trim().Length > 998
            ? sanitized.Trim()[..998]  // RFC 5322 max line length
            : sanitized.Trim();
    }

    /// <summary>
    /// Sanitize email subject to prevent header injection
    /// </summary>
    public static string SanitizeSubject(string? subject)
    {
        if (string.IsNullOrEmpty(subject))
            return string.Empty;

        // Remove header injection characters
        var sanitized = SanitizeHeader(subject);

        // Limit subject length (reasonable max)
        return sanitized.Length > 255 ? sanitized[..255] : sanitized;
    }

    /// <summary>
    /// Sanitize email name (display name) to prevent injection
    /// </summary>
    public static string SanitizeName(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return string.Empty;

        // Remove header injection characters and limit length
        var sanitized = SanitizeHeader(name);

        // Remove quotes and special chars that could break MIME encoding
        sanitized = sanitized.Replace("\"", "'").Replace("<", "").Replace(">", "");

        return sanitized.Length > 128 ? sanitized[..128] : sanitized;
    }

    /// <summary>
    /// Sanitize HTML email body to prevent XSS attacks
    /// Removes dangerous tags and attributes while preserving safe formatting
    /// </summary>
    public static string SanitizeHtml(string? htmlBody)
    {
        if (string.IsNullOrEmpty(htmlBody))
            return string.Empty;

        var sanitized = htmlBody;

        // Remove script tags and contents
        sanitized = Regex.Replace(sanitized, @"<script\b[^<]*(?:(?!<\/script>)<[^<]*)*<\/script>", "", RegexOptions.IgnoreCase);

        // Remove iframe tags
        sanitized = Regex.Replace(sanitized, @"<iframe\b[^>]*>.*?<\/iframe>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        sanitized = Regex.Replace(sanitized, @"<iframe\b[^>]*\/?>", "", RegexOptions.IgnoreCase);

        // Remove object/embed tags
        sanitized = Regex.Replace(sanitized, @"<object\b[^>]*>.*?<\/object>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        sanitized = Regex.Replace(sanitized, @"<embed\b[^>]*\/?>", "", RegexOptions.IgnoreCase);

        // Remove form tags
        sanitized = Regex.Replace(sanitized, @"<form\b[^>]*>.*?<\/form>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);

        // Remove input/button/textarea
        sanitized = Regex.Replace(sanitized, @"<(input|button|textarea)\b[^>]*\/?>", "", RegexOptions.IgnoreCase);

        // Remove event handlers (onclick, onload, onerror, etc.)
        sanitized = EventHandlerPattern.Replace(sanitized, "");

        // Remove javascript: URLs in href and src attributes
        sanitized = JavascriptUrlPattern.Replace(sanitized, "$1=\"#\"");

        // Remove data: URLs in src (can be used for XSS)
        sanitized = Regex.Replace(sanitized, @"(src\s*=\s*[""'])data:[^""']*[""']", "$1\"\"", RegexOptions.IgnoreCase);

        // Remove style attributes with expression() or javascript
        sanitized = Regex.Replace(sanitized, @"style\s*=\s*[""'][^""']*(?:expression|javascript)[^""']*[""']", "", RegexOptions.IgnoreCase);

        // Remove base tag (can redirect all links)
        sanitized = Regex.Replace(sanitized, @"<base\b[^>]*\/?>", "", RegexOptions.IgnoreCase);

        // Remove meta refresh redirects
        sanitized = Regex.Replace(sanitized, @"<meta\b[^>]*http-equiv\s*=\s*[""']?refresh[^>]*>", "", RegexOptions.IgnoreCase);

        // Remove link tags that could load external resources
        sanitized = Regex.Replace(sanitized, @"<link\b[^>]*\/?>", "", RegexOptions.IgnoreCase);

        return sanitized;
    }

    /// <summary>
    /// Validate and sanitize email address format
    /// </summary>
    public static string SanitizeEmail(string? email)
    {
        if (string.IsNullOrEmpty(email))
            return string.Empty;

        // Remove any whitespace
        var sanitized = email.Trim();

        // Remove header injection characters
        sanitized = SanitizeHeader(sanitized);

        // Basic email validation pattern
        if (!Regex.IsMatch(sanitized, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
            return string.Empty;

        return sanitized.ToLowerInvariant();
    }

    /// <summary>
    /// Sanitize custom header key to ensure it's a valid header name
    /// </summary>
    public static string SanitizeHeaderKey(string? headerKey)
    {
        if (string.IsNullOrEmpty(headerKey))
            return string.Empty;

        // Header names should only contain ASCII letters, digits, and hyphens
        var sanitized = Regex.Replace(headerKey, @"[^A-Za-z0-9\-]", "");

        // Limit length
        return sanitized.Length > 64 ? sanitized[..64] : sanitized;
    }

    [GeneratedRegex(@"[\r\n\0]", RegexOptions.Compiled)]
    private static partial Regex HeaderInjectionRegex();

    [GeneratedRegex(@"<(script|iframe|object|embed|form|input|button|textarea)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DangerousTagsRegex();

    [GeneratedRegex(@"\s+on\w+\s*=\s*[""'][^""']*[""']", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex EventHandlerRegex();

    [GeneratedRegex(@"(href|src)\s*=\s*[""']javascript:[^""']*[""']", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex JavascriptUrlRegex();
}
