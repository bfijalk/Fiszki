using FluentValidation;
using Fiszki.Services.Commands;

namespace Fiszki.Services.Validation;

/// <summary>Spec account-settings, "Rules for the new password".</summary>
public class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    public const string ConfirmationMismatch = "Passwords don't match.";
    public const string SameAsCurrent = "The new password must be different from the current one.";
    public const string CurrentRequired = "Enter your current password.";

    public ChangePasswordCommandValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().WithMessage(CurrentRequired);
        RuleFor(x => x.NewPassword).FiszkiPassword();
        RuleFor(x => x.ConfirmPassword).Equal(x => x.NewPassword, StringComparer.Ordinal).WithMessage(ConfirmationMismatch);
        RuleFor(x => x.NewPassword).NotEqual(x => x.CurrentPassword, StringComparer.Ordinal).WithMessage(SameAsCurrent);
    }
}
