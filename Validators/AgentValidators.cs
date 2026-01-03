using FluentValidation;
using DevApi.DTOs;

namespace DevApi.Validators;

/// <summary>
/// Validators for agent-related DTOs (campaigns, leads, email accounts)
/// </summary>

#region Campaign Validators

public class CreateCampaignRequestValidator : AbstractValidator<CreateCampaignRequest>
{
    private static readonly string[] ValidTypes = { "outreach", "nurture", "cold", "warm", "followup" };

    public CreateCampaignRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Campaign name is required")
            .MinimumLength(2).WithMessage("Campaign name must be at least 2 characters")
            .MaximumLength(100).WithMessage("Campaign name must not exceed 100 characters");

        RuleFor(x => x.Description)
            .MaximumLength(500).WithMessage("Description must not exceed 500 characters")
            .When(x => !string.IsNullOrEmpty(x.Description));

        RuleFor(x => x.Type)
            .NotEmpty().WithMessage("Campaign type is required")
            .Must(type => ValidTypes.Contains(type.ToLowerInvariant()))
            .WithMessage($"Campaign type must be one of: {string.Join(", ", ValidTypes)}");
    }
}

public class UpdateCampaignRequestValidator : AbstractValidator<UpdateCampaignRequest>
{
    private static readonly string[] ValidTypes = { "outreach", "nurture", "cold", "warm", "followup" };
    private static readonly string[] ValidStatuses = { "draft", "active", "paused", "completed", "archived" };

    public UpdateCampaignRequestValidator()
    {
        RuleFor(x => x.Name)
            .MinimumLength(2).WithMessage("Campaign name must be at least 2 characters")
            .MaximumLength(100).WithMessage("Campaign name must not exceed 100 characters")
            .When(x => !string.IsNullOrEmpty(x.Name));

        RuleFor(x => x.Description)
            .MaximumLength(500).WithMessage("Description must not exceed 500 characters")
            .When(x => x.Description != null);

        RuleFor(x => x.Status)
            .Must(status => ValidStatuses.Contains(status!.ToLowerInvariant()))
            .WithMessage($"Status must be one of: {string.Join(", ", ValidStatuses)}")
            .When(x => !string.IsNullOrEmpty(x.Status));

        RuleFor(x => x.Type)
            .Must(type => ValidTypes.Contains(type!.ToLowerInvariant()))
            .WithMessage($"Type must be one of: {string.Join(", ", ValidTypes)}")
            .When(x => !string.IsNullOrEmpty(x.Type));
    }
}

#endregion

#region Lead Validators

public class CreateLeadRequestValidator : AbstractValidator<CreateLeadRequest>
{
    public CreateLeadRequestValidator()
    {
        RuleFor(x => x.CampaignId)
            .NotEmpty().WithMessage("Campaign ID is required");

        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required")
            .EmailAddress().WithMessage("Invalid email format")
            .MaximumLength(256).WithMessage("Email must not exceed 256 characters");

        RuleFor(x => x.FirstName)
            .MaximumLength(100).WithMessage("First name must not exceed 100 characters")
            .When(x => !string.IsNullOrEmpty(x.FirstName));

        RuleFor(x => x.LastName)
            .MaximumLength(100).WithMessage("Last name must not exceed 100 characters")
            .When(x => !string.IsNullOrEmpty(x.LastName));

        RuleFor(x => x.Phone)
            .MaximumLength(30).WithMessage("Phone must not exceed 30 characters")
            .Matches(@"^[\d\s\+\-\(\)\.]+$").WithMessage("Phone contains invalid characters")
            .When(x => !string.IsNullOrEmpty(x.Phone));

        RuleFor(x => x.Company)
            .MaximumLength(200).WithMessage("Company must not exceed 200 characters")
            .When(x => !string.IsNullOrEmpty(x.Company));

        RuleFor(x => x.Title)
            .MaximumLength(200).WithMessage("Title must not exceed 200 characters")
            .When(x => !string.IsNullOrEmpty(x.Title));

        RuleFor(x => x.Location)
            .MaximumLength(200).WithMessage("Location must not exceed 200 characters")
            .When(x => !string.IsNullOrEmpty(x.Location));

        RuleFor(x => x.LinkedInUrl)
            .MaximumLength(500).WithMessage("LinkedIn URL must not exceed 500 characters")
            .Must(url => url!.Contains("linkedin.com")).WithMessage("Must be a valid LinkedIn URL")
            .When(x => !string.IsNullOrEmpty(x.LinkedInUrl));

        RuleFor(x => x.Source)
            .MaximumLength(100).WithMessage("Source must not exceed 100 characters")
            .When(x => !string.IsNullOrEmpty(x.Source));

        RuleFor(x => x.Notes)
            .MaximumLength(2000).WithMessage("Notes must not exceed 2000 characters")
            .When(x => !string.IsNullOrEmpty(x.Notes));

        RuleFor(x => x.Tags)
            .MaximumLength(500).WithMessage("Tags must not exceed 500 characters")
            .When(x => !string.IsNullOrEmpty(x.Tags));
    }
}

public class UpdateLeadRequestValidator : AbstractValidator<UpdateLeadRequest>
{
    private static readonly string[] ValidStatuses = { "new", "contacted", "qualified", "responded", "converted", "lost", "unsubscribed" };

    public UpdateLeadRequestValidator()
    {
        RuleFor(x => x.Email)
            .EmailAddress().WithMessage("Invalid email format")
            .MaximumLength(256).WithMessage("Email must not exceed 256 characters")
            .When(x => !string.IsNullOrEmpty(x.Email));

        RuleFor(x => x.FirstName)
            .MaximumLength(100).WithMessage("First name must not exceed 100 characters")
            .When(x => x.FirstName != null);

        RuleFor(x => x.LastName)
            .MaximumLength(100).WithMessage("Last name must not exceed 100 characters")
            .When(x => x.LastName != null);

        RuleFor(x => x.Status)
            .Must(status => ValidStatuses.Contains(status!.ToLowerInvariant()))
            .WithMessage($"Status must be one of: {string.Join(", ", ValidStatuses)}")
            .When(x => !string.IsNullOrEmpty(x.Status));

        RuleFor(x => x.Score)
            .InclusiveBetween(0, 100).WithMessage("Score must be between 0 and 100")
            .When(x => x.Score.HasValue);

        RuleFor(x => x.Notes)
            .MaximumLength(2000).WithMessage("Notes must not exceed 2000 characters")
            .When(x => x.Notes != null);
    }
}

public class BulkLeadImportRequestValidator : AbstractValidator<BulkLeadImportRequest>
{
    public BulkLeadImportRequestValidator()
    {
        RuleFor(x => x.CampaignId)
            .NotEmpty().WithMessage("Campaign ID is required");

        RuleFor(x => x.Leads)
            .NotEmpty().WithMessage("At least one lead is required")
            .Must(leads => leads.Count <= 1000).WithMessage("Maximum 1000 leads per import");

        RuleForEach(x => x.Leads)
            .SetValidator(new CreateLeadRequestValidator());
    }
}

#endregion

#region Email Account Validators

public class CreateEmailAccountRequestValidator : AbstractValidator<CreateEmailAccountRequest>
{
    private static readonly string[] ValidProviders = { "smtp", "gmail", "outlook", "sendgrid", "mailgun", "ses" };

    public CreateEmailAccountRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required")
            .EmailAddress().WithMessage("Invalid email format")
            .MaximumLength(256).WithMessage("Email must not exceed 256 characters");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Account name is required")
            .MaximumLength(100).WithMessage("Name must not exceed 100 characters");

        RuleFor(x => x.Provider)
            .NotEmpty().WithMessage("Provider is required")
            .Must(provider => ValidProviders.Contains(provider.ToLowerInvariant()))
            .WithMessage($"Provider must be one of: {string.Join(", ", ValidProviders)}");

        RuleFor(x => x.DailyLimit)
            .InclusiveBetween(1, 10000).WithMessage("Daily limit must be between 1 and 10000");

        RuleFor(x => x.SmtpHost)
            .MaximumLength(256).WithMessage("SMTP host must not exceed 256 characters")
            .When(x => !string.IsNullOrEmpty(x.SmtpHost));

        RuleFor(x => x.SmtpPort)
            .InclusiveBetween(1, 65535).WithMessage("SMTP port must be between 1 and 65535")
            .When(x => x.SmtpPort.HasValue);

        RuleFor(x => x.SmtpUsername)
            .MaximumLength(256).WithMessage("SMTP username must not exceed 256 characters")
            .When(x => !string.IsNullOrEmpty(x.SmtpUsername));

        RuleFor(x => x.SmtpPassword)
            .MaximumLength(512).WithMessage("SMTP password must not exceed 512 characters")
            .When(x => !string.IsNullOrEmpty(x.SmtpPassword));

        RuleFor(x => x.ImapHost)
            .MaximumLength(256).WithMessage("IMAP host must not exceed 256 characters")
            .When(x => !string.IsNullOrEmpty(x.ImapHost));

        RuleFor(x => x.ImapPort)
            .InclusiveBetween(1, 65535).WithMessage("IMAP port must be between 1 and 65535")
            .When(x => x.ImapPort.HasValue);

        RuleFor(x => x.ImapUsername)
            .MaximumLength(256).WithMessage("IMAP username must not exceed 256 characters")
            .When(x => !string.IsNullOrEmpty(x.ImapUsername));

        RuleFor(x => x.ImapPassword)
            .MaximumLength(512).WithMessage("IMAP password must not exceed 512 characters")
            .When(x => !string.IsNullOrEmpty(x.ImapPassword));
    }
}

public class UpdateEmailAccountRequestValidator : AbstractValidator<UpdateEmailAccountRequest>
{
    private static readonly string[] ValidStatuses = { "active", "paused", "warmup", "warming", "disabled", "suspended" };

    public UpdateEmailAccountRequestValidator()
    {
        RuleFor(x => x.Name)
            .MaximumLength(100).WithMessage("Name must not exceed 100 characters")
            .When(x => x.Name != null);

        RuleFor(x => x.Status)
            .Must(status => ValidStatuses.Contains(status!.ToLowerInvariant()))
            .WithMessage($"Status must be one of: {string.Join(", ", ValidStatuses)}")
            .When(x => !string.IsNullOrEmpty(x.Status));

        RuleFor(x => x.DailyLimit)
            .InclusiveBetween(1, 10000).WithMessage("Daily limit must be between 1 and 10000")
            .When(x => x.DailyLimit.HasValue);

        RuleFor(x => x.SmtpHost)
            .MaximumLength(256).WithMessage("SMTP host must not exceed 256 characters")
            .When(x => !string.IsNullOrEmpty(x.SmtpHost));

        RuleFor(x => x.SmtpPort)
            .InclusiveBetween(1, 65535).WithMessage("SMTP port must be between 1 and 65535")
            .When(x => x.SmtpPort.HasValue);

        RuleFor(x => x.SmtpUsername)
            .MaximumLength(256).WithMessage("SMTP username must not exceed 256 characters")
            .When(x => !string.IsNullOrEmpty(x.SmtpUsername));

        RuleFor(x => x.SmtpPassword)
            .MaximumLength(512).WithMessage("SMTP password must not exceed 512 characters")
            .When(x => !string.IsNullOrEmpty(x.SmtpPassword));
    }
}

#endregion
