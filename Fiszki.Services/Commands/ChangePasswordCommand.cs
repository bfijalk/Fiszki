namespace Fiszki.Services.Commands;

/// <summary>
/// A password change on the Account page (spec account-settings). Passwords are used exactly as typed: nothing is
/// trimmed, as on the sign-in pages. <see cref="ToString"/> never shows them.
/// </summary>
public sealed record ChangePasswordCommand(Guid UserId, string CurrentPassword, string NewPassword, string ConfirmPassword)
{
    public override string ToString() => $"ChangePasswordCommand {{ UserId = {UserId} }}";
}
