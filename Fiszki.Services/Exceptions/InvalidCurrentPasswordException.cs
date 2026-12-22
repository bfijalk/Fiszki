namespace Fiszki.Services.Exceptions;

/// <summary>A password change was refused because the current password is wrong (spec account-settings).</summary>
public class InvalidCurrentPasswordException : Exception
{
    public const string UserMessage = "The current password is incorrect.";

    public InvalidCurrentPasswordException() : base(UserMessage) { }
}
