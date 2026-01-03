using FluentValidation;
using DevApi.DTOs;

namespace DevApi.Validators;

/// <summary>
/// Validators for persona and team DTOs
/// </summary>

#region Team Validators

public class CreateTeamRequestValidator : AbstractValidator<CreateTeamRequest>
{
    public CreateTeamRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Team name is required")
            .MinimumLength(2).WithMessage("Team name must be at least 2 characters")
            .MaximumLength(100).WithMessage("Team name must not exceed 100 characters");

        RuleFor(x => x.Description)
            .MaximumLength(500).WithMessage("Description must not exceed 500 characters")
            .When(x => !string.IsNullOrEmpty(x.Description));

        RuleFor(x => x.MaxCapacity)
            .InclusiveBetween(1, 1000).WithMessage("Max capacity must be between 1 and 1000");
    }
}

public class UpdateTeamRequestValidator : AbstractValidator<UpdateTeamRequest>
{
    public UpdateTeamRequestValidator()
    {
        RuleFor(x => x.Name)
            .MinimumLength(2).WithMessage("Team name must be at least 2 characters")
            .MaximumLength(100).WithMessage("Team name must not exceed 100 characters")
            .When(x => !string.IsNullOrEmpty(x.Name));

        RuleFor(x => x.Description)
            .MaximumLength(500).WithMessage("Description must not exceed 500 characters")
            .When(x => x.Description != null);

        RuleFor(x => x.MaxCapacity)
            .InclusiveBetween(1, 1000).WithMessage("Max capacity must be between 1 and 1000")
            .When(x => x.MaxCapacity.HasValue);
    }
}

#endregion

#region Persona Validators

public class CreatePersonaRequestValidator : AbstractValidator<CreatePersonaRequest>
{
    private static readonly string[] ValidRoles = { "sales", "support", "marketing", "executive", "custom" };
    private static readonly string[] ValidTones = { "professional", "friendly", "casual", "formal", "enthusiastic", "empathetic" };

    public CreatePersonaRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Persona name is required")
            .MinimumLength(2).WithMessage("Persona name must be at least 2 characters")
            .MaximumLength(100).WithMessage("Persona name must not exceed 100 characters");

        RuleFor(x => x.FirstName)
            .MaximumLength(100).WithMessage("First name must not exceed 100 characters")
            .When(x => !string.IsNullOrEmpty(x.FirstName));

        RuleFor(x => x.LastName)
            .MaximumLength(100).WithMessage("Last name must not exceed 100 characters")
            .When(x => !string.IsNullOrEmpty(x.LastName));

        RuleFor(x => x.Email)
            .EmailAddress().WithMessage("Invalid email format")
            .MaximumLength(256).WithMessage("Email must not exceed 256 characters")
            .When(x => !string.IsNullOrEmpty(x.Email));

        RuleFor(x => x.Phone)
            .MaximumLength(30).WithMessage("Phone must not exceed 30 characters")
            .When(x => !string.IsNullOrEmpty(x.Phone));

        RuleFor(x => x.Title)
            .MaximumLength(200).WithMessage("Title must not exceed 200 characters")
            .When(x => !string.IsNullOrEmpty(x.Title));

        RuleFor(x => x.Department)
            .MaximumLength(100).WithMessage("Department must not exceed 100 characters")
            .When(x => !string.IsNullOrEmpty(x.Department));

        RuleFor(x => x.Role)
            .NotEmpty().WithMessage("Role is required")
            .Must(role => ValidRoles.Contains(role.ToLowerInvariant()))
            .WithMessage($"Role must be one of: {string.Join(", ", ValidRoles)}");

        RuleFor(x => x.Tone)
            .NotEmpty().WithMessage("Tone is required")
            .Must(tone => ValidTones.Contains(tone.ToLowerInvariant()))
            .WithMessage($"Tone must be one of: {string.Join(", ", ValidTones)}");

        RuleFor(x => x.Bio)
            .MaximumLength(2000).WithMessage("Bio must not exceed 2000 characters")
            .When(x => !string.IsNullOrEmpty(x.Bio));

        RuleFor(x => x.Avatar)
            .MaximumLength(500).WithMessage("Avatar URL must not exceed 500 characters")
            .When(x => !string.IsNullOrEmpty(x.Avatar));

        RuleFor(x => x.Timezone)
            .MaximumLength(50).WithMessage("Timezone must not exceed 50 characters")
            .When(x => !string.IsNullOrEmpty(x.Timezone));

        RuleFor(x => x.WorkingHours)
            .MaximumLength(100).WithMessage("Working hours must not exceed 100 characters")
            .When(x => !string.IsNullOrEmpty(x.WorkingHours));
    }
}

public class UpdatePersonaRequestValidator : AbstractValidator<UpdatePersonaRequest>
{
    private static readonly string[] ValidRoles = { "sales", "support", "marketing", "executive", "custom" };
    private static readonly string[] ValidTones = { "professional", "friendly", "casual", "formal", "enthusiastic", "empathetic" };

    public UpdatePersonaRequestValidator()
    {
        RuleFor(x => x.Name)
            .MinimumLength(2).WithMessage("Persona name must be at least 2 characters")
            .MaximumLength(100).WithMessage("Persona name must not exceed 100 characters")
            .When(x => !string.IsNullOrEmpty(x.Name));

        RuleFor(x => x.FirstName)
            .MaximumLength(100).WithMessage("First name must not exceed 100 characters")
            .When(x => x.FirstName != null);

        RuleFor(x => x.LastName)
            .MaximumLength(100).WithMessage("Last name must not exceed 100 characters")
            .When(x => x.LastName != null);

        RuleFor(x => x.Email)
            .EmailAddress().WithMessage("Invalid email format")
            .MaximumLength(256).WithMessage("Email must not exceed 256 characters")
            .When(x => !string.IsNullOrEmpty(x.Email));

        RuleFor(x => x.Role)
            .Must(role => ValidRoles.Contains(role!.ToLowerInvariant()))
            .WithMessage($"Role must be one of: {string.Join(", ", ValidRoles)}")
            .When(x => !string.IsNullOrEmpty(x.Role));

        RuleFor(x => x.Tone)
            .Must(tone => ValidTones.Contains(tone!.ToLowerInvariant()))
            .WithMessage($"Tone must be one of: {string.Join(", ", ValidTones)}")
            .When(x => !string.IsNullOrEmpty(x.Tone));

        RuleFor(x => x.Bio)
            .MaximumLength(2000).WithMessage("Bio must not exceed 2000 characters")
            .When(x => x.Bio != null);

        RuleFor(x => x.Avatar)
            .MaximumLength(500).WithMessage("Avatar URL must not exceed 500 characters")
            .When(x => x.Avatar != null);
    }
}

#endregion
