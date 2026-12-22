using FluentValidation;

namespace Fiszki.Services.Validation;

/// <summary>The rules every new Fiszki password follows, at registration and when it is changed.</summary>
public static class PasswordRules
{
    public const int MinLength = 3;
    public const int MaxLength = 128;

    /// <summary>Required, 3 to 128 characters, at least one digit.</summary>
    public static IRuleBuilderOptions<T, string> FiszkiPassword<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MinimumLength(MinLength).MaximumLength(MaxLength)
            .Matches("[0-9]").WithMessage("Password must contain digit");
}
