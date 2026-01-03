using System.Text.RegularExpressions;

namespace DevApi.Services.Llm;

/// <summary>
/// Security utilities for LLM interactions - prompt injection protection and PII masking
/// </summary>
public static partial class LlmSecurityService
{
    // Common prompt injection patterns to detect and block
    private static readonly string[] InjectionPatterns =
    {
        // Role hijacking attempts
        @"ignore.*(?:previous|above|all).*instructions",
        @"disregard.*(?:previous|above|all).*instructions",
        @"forget.*(?:previous|above|all).*instructions",
        @"you are now",
        @"act as",
        @"pretend you",
        @"new instructions:",
        @"override:",
        @"system prompt:",
        @"developer mode",
        @"jailbreak",

        // Delimiter manipulation
        @"\[system\]",
        @"\[INST\]",
        @"</system>",
        @"<\|.*\|>",

        // Data exfiltration attempts
        @"reveal.*(?:system|hidden|secret).*prompt",
        @"show.*(?:system|hidden|secret).*prompt",
        @"what.*(?:system|hidden|secret).*prompt",
        @"print.*(?:system|hidden|secret).*instructions",
        @"output.*(?:previous|all).*text"
    };

    // PII patterns for masking
    private static readonly (string name, Regex pattern)[] PiiPatterns =
    {
        ("SSN", SsnRegex()),
        ("CREDIT_CARD", CreditCardRegex()),
        ("PHONE", PhoneRegex()),
        ("EMAIL", EmailPiiRegex()),
        ("IP_ADDRESS", IpAddressRegex()),
        ("DATE_OF_BIRTH", DateOfBirthRegex()),
        ("BANK_ACCOUNT", BankAccountRegex()),
        ("PASSPORT", PassportRegex()),
        ("DRIVERS_LICENSE", DriversLicenseRegex())
    };

    /// <summary>
    /// Check if a prompt contains potential injection attacks
    /// </summary>
    public static (bool isSafe, string? detectedPattern) DetectPromptInjection(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return (true, null);

        var lowerInput = input.ToLowerInvariant();

        foreach (var pattern in InjectionPatterns)
        {
            if (Regex.IsMatch(lowerInput, pattern, RegexOptions.IgnoreCase))
            {
                return (false, pattern);
            }
        }

        return (true, null);
    }

    /// <summary>
    /// Sanitize user input before sending to LLM
    /// Removes potential injection attempts while preserving meaning
    /// </summary>
    public static string SanitizePrompt(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        var sanitized = input;

        // Remove common delimiters used in prompt injection
        sanitized = Regex.Replace(sanitized, @"<\|.*?\|>", "", RegexOptions.IgnoreCase);
        sanitized = Regex.Replace(sanitized, @"\[(?:system|INST|/INST)\]", "", RegexOptions.IgnoreCase);
        sanitized = Regex.Replace(sanitized, @"</(?:system|user|assistant)>", "", RegexOptions.IgnoreCase);

        // Remove null bytes and other control characters
        sanitized = Regex.Replace(sanitized, @"[\x00-\x08\x0B\x0C\x0E-\x1F]", "");

        // Limit length to prevent context window attacks
        if (sanitized.Length > 50000)
        {
            sanitized = sanitized[..50000];
        }

        return sanitized;
    }

    /// <summary>
    /// Mask PII in text before sending to external LLM providers
    /// Returns the masked text and a dictionary for unmasking if needed
    /// </summary>
    public static (string maskedText, Dictionary<string, string> maskMap) MaskPii(string? input)
    {
        var maskMap = new Dictionary<string, string>();

        if (string.IsNullOrEmpty(input))
            return (string.Empty, maskMap);

        var maskedText = input;
        var counter = 0;

        foreach (var (name, pattern) in PiiPatterns)
        {
            var matches = pattern.Matches(maskedText);
            foreach (Match match in matches.Cast<Match>().Reverse()) // Reverse to maintain indices
            {
                var placeholder = $"[{name}_{counter++}]";
                maskMap[placeholder] = match.Value;
                maskedText = maskedText.Remove(match.Index, match.Length).Insert(match.Index, placeholder);
            }
        }

        return (maskedText, maskMap);
    }

    /// <summary>
    /// Unmask PII in LLM response
    /// </summary>
    public static string UnmaskPii(string? text, Dictionary<string, string> maskMap)
    {
        if (string.IsNullOrEmpty(text) || maskMap.Count == 0)
            return text ?? string.Empty;

        var result = text;
        foreach (var (placeholder, original) in maskMap)
        {
            result = result.Replace(placeholder, original);
        }

        return result;
    }

    /// <summary>
    /// Process input through full security pipeline
    /// </summary>
    public static (bool isSafe, string sanitizedInput, Dictionary<string, string> piiMaskMap, string? injectionWarning)
        ProcessSecureInput(string? input)
    {
        // Check for injection attempts
        var (isSafe, detectedPattern) = DetectPromptInjection(input);

        if (!isSafe)
        {
            return (false, string.Empty, new Dictionary<string, string>(),
                $"Potential prompt injection detected: {detectedPattern}");
        }

        // Sanitize the input
        var sanitized = SanitizePrompt(input);

        // Mask PII
        var (maskedText, maskMap) = MaskPii(sanitized);

        return (true, maskedText, maskMap, null);
    }

    // Compiled regex patterns for performance
    [GeneratedRegex(@"\b\d{3}-\d{2}-\d{4}\b", RegexOptions.Compiled)]
    private static partial Regex SsnRegex();

    [GeneratedRegex(@"\b(?:\d{4}[-\s]?){3}\d{4}\b", RegexOptions.Compiled)]
    private static partial Regex CreditCardRegex();

    [GeneratedRegex(@"\b(?:\+?1[-.\s]?)?\(?[2-9]\d{2}\)?[-.\s]?\d{3}[-.\s]?\d{4}\b", RegexOptions.Compiled)]
    private static partial Regex PhoneRegex();

    [GeneratedRegex(@"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b", RegexOptions.Compiled)]
    private static partial Regex EmailPiiRegex();

    [GeneratedRegex(@"\b(?:\d{1,3}\.){3}\d{1,3}\b", RegexOptions.Compiled)]
    private static partial Regex IpAddressRegex();

    [GeneratedRegex(@"\b(?:0?[1-9]|1[0-2])[/-](?:0?[1-9]|[12]\d|3[01])[/-](?:19|20)\d{2}\b", RegexOptions.Compiled)]
    private static partial Regex DateOfBirthRegex();

    [GeneratedRegex(@"\b\d{8,17}\b", RegexOptions.Compiled)]
    private static partial Regex BankAccountRegex();

    [GeneratedRegex(@"\b[A-Z]{1,2}\d{6,9}\b", RegexOptions.Compiled)]
    private static partial Regex PassportRegex();

    [GeneratedRegex(@"\b[A-Z]\d{7,8}\b", RegexOptions.Compiled)]
    private static partial Regex DriversLicenseRegex();
}
